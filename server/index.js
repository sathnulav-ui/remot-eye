
const express = require("express");
const http = require("http");
const crypto = require("crypto");
const { WebSocketServer, WebSocket } = require("ws");

const app = express();
const server = http.createServer(app);

const wss = new WebSocketServer({
  server,
  maxPayload: 64 * 1024
});

const clients = new Map();
const pending = new Map();
const sessions = new Map();
const adminRequestWindows = new Map();
const ADMIN_REQUEST_LIMIT = 8;
const ADMIN_REQUEST_WINDOW_MS = 60 * 1000;
const PENDING_REQUEST_TTL_MS = 60 * 1000;

const PORT = process.env.PORT || 10000;
const ADMIN_TOKEN = process.env.ADMIN_TOKEN || "";
const CLIENT_PASSWORD_TTL_MS = 5 * 60 * 1000;

app.get("/", (req, res) => {
  res.json({
    name: "REMOTE EYE",
    status: "online",
    service: "Connection Server",
    version: "1.0.0"
  });
});

app.get("/health", (req, res) => {
  res.json({ status: "healthy" });
});

function send(ws, data) {
  if (ws && ws.readyState === WebSocket.OPEN) {
    ws.send(JSON.stringify(data));
  }
}

function makeId() {
  return crypto.randomBytes(5).toString("hex").toUpperCase();
}

function makeOneTimePassword() {
  return String(crypto.randomInt(0, 1000000)).padStart(6, "0");
}

function safeTokenCompare(received, expected) {
  if (typeof received !== "string" || !expected) return false;

  const a = Buffer.from(received, "utf8");
  const b = Buffer.from(expected, "utf8");

  return a.length === b.length &&
    crypto.timingSafeEqual(a, b);
}

function allowAdminRequest(adminId) {
  const now = Date.now();
  const current = adminRequestWindows.get(adminId) || [];
  const recent = current.filter((time) => now - time < ADMIN_REQUEST_WINDOW_MS);

  if (recent.length >= ADMIN_REQUEST_LIMIT) {
    adminRequestWindows.set(adminId, recent);
    return false;
  }

  recent.push(now);
  adminRequestWindows.set(adminId, recent);
  return true;
}

function removeSession(sessionId) {
  const session = sessions.get(sessionId);
  if (!session) return;

  send(session.admin, { type: "disconnected" });
  send(session.client, { type: "disconnected" });

  session.admin.sessionId = null;
  session.client.sessionId = null;

  sessions.delete(sessionId);
}

wss.on("connection", (ws) => {
  ws.role = null;
  ws.id = null;
  ws.sessionId = null;

  send(ws, {
    type: "connected",
    message: "Welcome to REMOTE EYE Server"
  });

  ws.on("message", (raw) => {
    let data;

    try {
      data = JSON.parse(raw.toString());
    } catch {
      return send(ws, {
        type: "error",
        message: "Invalid message"
      });
    }

    if (!data || typeof data.type !== "string") return;

    if (data.type === "register") {
      if (ws.role) return;

      if (!["client", "admin"].includes(data.role)) {
        return send(ws, {
          type: "error",
          message: "Invalid role"
        });
      }

      // Admin must provide the secret configured on the server.
      if (data.role === "admin") {
        if (!safeTokenCompare(data.token, ADMIN_TOKEN)) {
          send(ws, {
            type: "error",
            message: "Admin authentication failed"
          });

          ws.close(1008, "Authentication failed");
          return;
        }
      }

      ws.role = data.role;
      ws.id = makeId();

      if (data.role === "client") {
        ws.oneTimePassword = makeOneTimePassword();
        ws.passwordExpiresAt = Date.now() + CLIENT_PASSWORD_TTL_MS;
        clients.set(ws.id, ws);
      }

      send(ws, {
        type: "registered",
        id: ws.id,
        role: ws.role,
        ...(data.role === "client" ? {
          oneTimePassword: ws.oneTimePassword,
          passwordExpiresInSeconds: Math.floor(CLIENT_PASSWORD_TTL_MS / 1000)
        } : {})
      });

      return;
    }

    if (!ws.role) {
      return send(ws, {
        type: "error",
        message: "Register first"
      });
    }

    if (data.type === "request") {
      if (ws.role !== "admin") return;

      if (typeof data.targetId !== "string") return;

      if (!allowAdminRequest(ws.id)) {
        return send(ws, {
          type: "error",
          message: "Too many connection attempts. Please wait one minute."
        });
      }

      const client = clients.get(data.targetId);

      if (!client || client.readyState !== WebSocket.OPEN) {
        return send(ws, {
          type: "error",
          message: "Computer is offline"
        });
      }

      if (Date.now() > client.passwordExpiresAt) {
        return send(ws, {
          type: "error",
          message: "One-time password expired. Ask the client to reconnect for a new password."
        });
      }

      if (!safeTokenCompare(data.password, client.oneTimePassword)) {
        return send(ws, {
          type: "error",
          message: "Invalid one-time password"
        });
      }

      // Consume the password as soon as a valid connection request is made.
      client.oneTimePassword = null;
      client.passwordExpiresAt = 0;

      const requestId = crypto.randomUUID();

      const timeout = setTimeout(() => {
        const request = pending.get(requestId);
        if (!request) return;
        pending.delete(requestId);
        send(request.admin, {
          type: "error",
          message: "Client approval request timed out."
        });
        send(request.client, {
          type: "connection_request_expired",
          requestId
        });
      }, PENDING_REQUEST_TTL_MS);

      pending.set(requestId, {
        admin: ws,
        client,
        timeout
      });

      send(client, {
        type: "connection_request",
        requestId,
        adminId: ws.id
      });

      send(ws, {
        type: "request_sent",
        requestId
      });

      return;
    }

    if (data.type === "accept" || data.type === "reject") {
      if (ws.role !== "client") return;

      const request = pending.get(data.requestId);

      if (!request || request.client !== ws) return;

      clearTimeout(request.timeout);
      pending.delete(data.requestId);

      if (data.type === "reject") {
        send(request.admin, { type: "rejected" });
        return;
      }

      const sessionId = crypto.randomUUID();

      sessions.set(sessionId, {
        admin: request.admin,
        client: ws,
        controlEnabled: false
      });

      ws.sessionId = sessionId;
      request.admin.sessionId = sessionId;

      send(ws, { type: "accepted", sessionId });
      send(request.admin, { type: "accepted", sessionId });

      return;
    }

    const session = sessions.get(ws.sessionId);

    if (!session) return;

    if (data.type === "control_request") {
      if (ws !== session.admin) return;

      send(session.client, {
        type: "control_permission_request",
        adminId: ws.id
      });

      return;
    }

    if (data.type === "control_permission") {
      if (ws !== session.client) return;

      session.controlEnabled = data.allowed === true;

      send(session.admin, {
        type: "control_permission",
        allowed: session.controlEnabled
      });

      return;
    }

    if (data.type === "remote_input") {
      if (ws !== session.admin || !session.controlEnabled) return;
      if (!data.payload || typeof data.payload !== "object") return;

      const action = data.payload.action;

      if (!["mouse_move", "mouse_click", "mouse_scroll", "key_down", "key_up"].includes(action)) {
        return;
      }

      send(session.client, {
        type: "remote_input",
        payload: data.payload
      });

      return;
    }

    if (["offer", "answer", "ice"].includes(data.type)) {
      const peer = session.admin === ws
        ? session.client
        : session.admin;

      send(peer, {
        type: data.type,
        payload: data.payload
      });

      return;
    }

    if (data.type === "disconnect") {
      removeSession(ws.sessionId);
    }
  });

  ws.on("close", () => {
    if (ws.id && clients.get(ws.id) === ws) {
      clients.delete(ws.id);
    }

    if (ws.role === "admin" && ws.id) {
      adminRequestWindows.delete(ws.id);
    }

    for (const [id, request] of pending) {
      if (request.admin === ws || request.client === ws) {
        clearTimeout(request.timeout);
        pending.delete(id);
      }
    }

    if (ws.sessionId) {
      removeSession(ws.sessionId);
    }
  });

  ws.on("error", (error) => {
    console.error("WebSocket error:", error.message);
  });
});

server.listen(PORT, "0.0.0.0", () => {
  console.log("REMOTE EYE Server running on port " + PORT);
});
