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

// Detect half-open network connections so offline computers do not remain
// visible in the online client registry indefinitely.
const HEARTBEAT_INTERVAL_MS = 30 * 1000;
const heartbeatInterval = setInterval(() => {
  for (const ws of wss.clients) {
    if (ws.isAlive === false) {
      ws.terminate();
      continue;
    }

    ws.isAlive = false;
    if (ws.readyState === WebSocket.OPEN) {
      ws.ping();
    }
  }
}, HEARTBEAT_INTERVAL_MS);
heartbeatInterval.unref();

wss.on("close", () => clearInterval(heartbeatInterval));

const clients = new Map();
const pending = new Map();
const sessions = new Map();
const adminRequestWindows = new Map();

const ADMIN_REQUEST_LIMIT = 8;
const ADMIN_REQUEST_WINDOW_MS = 60 * 1000;
const PENDING_REQUEST_TTL_MS = 60 * 1000;
const CONTROL_REQUEST_TTL_MS = Math.max(
  100,
  Number(process.env.CONTROL_REQUEST_TTL_MS) || 60 * 1000
);
const CLIENT_PASSWORD_TTL_MS = 5 * 60 * 1000;

const PORT = process.env.PORT || 5000;
const ADMIN_TOKEN = process.env.ADMIN_TOKEN || "";
const TRUST_PROXY = process.env.TRUST_PROXY === "true";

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
  let id;
  do {
    id = crypto.randomBytes(5).toString("hex").toUpperCase();
  } while (clients.has(id));
  return id;
}

function makeOneTimePassword() {
  return String(crypto.randomInt(0, 1000000)).padStart(6, "0");
}

function refreshClientPassword(client) {
  if (!client || client.readyState !== WebSocket.OPEN || client.sessionId) return;

  client.oneTimePassword = makeOneTimePassword();
  client.passwordExpiresAt = Date.now() + CLIENT_PASSWORD_TTL_MS;

  send(client, {
    type: "credentials_refreshed",
    id: client.id,
    oneTimePassword: client.oneTimePassword,
    passwordExpiresInSeconds: Math.floor(CLIENT_PASSWORD_TTL_MS / 1000)
  });
}

function safeTokenCompare(received, expected) {
  if (typeof received !== "string" || typeof expected !== "string" || !expected) {
    return false;
  }

  const a = Buffer.from(received, "utf8");
  const b = Buffer.from(expected, "utf8");

  return a.length === b.length && crypto.timingSafeEqual(a, b);
}

function getClientIp(req) {
  if (TRUST_PROXY) {
    const forwarded = req.headers["x-forwarded-for"];
    if (typeof forwarded === "string" && forwarded.length <= 512) {
      const first = forwarded.split(",")[0].trim();
      if (first) return first;
    }
  }

  return req.socket.remoteAddress || "unknown";
}

const rateLimitCleanup = setInterval(() => {
  const now = Date.now();
  for (const [ip, attempts] of adminRequestWindows) {
    const recent = attempts.filter((time) => now - time < ADMIN_REQUEST_WINDOW_MS);
    if (recent.length === 0) adminRequestWindows.delete(ip);
    else adminRequestWindows.set(ip, recent);
  }
}, 10 * 60 * 1000);
rateLimitCleanup.unref();

function allowAdminRequest(ip) {
  const now = Date.now();
  const current = adminRequestWindows.get(ip) || [];
  const recent = current.filter((time) => now - time < ADMIN_REQUEST_WINDOW_MS);

  if (recent.length >= ADMIN_REQUEST_LIMIT) {
    adminRequestWindows.set(ip, recent);
    return false;
  }

  recent.push(now);
  adminRequestWindows.set(ip, recent);
  return true;
}

function validRemoteInput(payload) {
  if (!payload || typeof payload !== "object" || Array.isArray(payload)) {
    return false;
  }

  switch (payload.action) {
    case "mouse_move":
      return Number.isFinite(payload.x) && Number.isFinite(payload.y) &&
        payload.x >= 0 && payload.x <= 1 &&
        payload.y >= 0 && payload.y <= 1;

    case "mouse_click":
      return ["left", "right", "middle"].includes(payload.button);

    case "mouse_scroll":
      return Number.isInteger(payload.delta) &&
        payload.delta >= -1200 && payload.delta <= 1200;

    case "key_down":
    case "key_up":
      return Number.isInteger(payload.key) &&
        payload.key >= 1 && payload.key <= 255;

    default:
      return false;
  }
}

function removeSession(sessionId) {
  const session = sessions.get(sessionId);
  if (!session) return;

  if (session.controlRequestTimer) clearTimeout(session.controlRequestTimer);

  send(session.admin, { type: "disconnected", sessionId });
  send(session.client, { type: "disconnected", sessionId });

  session.admin.sessions?.delete(sessionId);
  if (session.client.sessionId === sessionId) session.client.sessionId = null;
  sessions.delete(sessionId);
}

function getSessionForMessage(ws, data) {
  if (ws.role === "client") {
    return ws.sessionId ? sessions.get(ws.sessionId) : null;
  }
  if (ws.role !== "admin" && ws.role !== "viewer") return null;

  const id = typeof data.sessionId === "string"
    ? data.sessionId
    : (ws.sessions?.size === 1 ? ws.sessions.values().next().value : null);
  const session = id ? sessions.get(id) : null;
  return session?.admin === ws ? session : null;
}

wss.on("connection", (ws, req) => {
  ws.role = null;
  ws.id = null;
  ws.sessionId = null;
  ws.sessions = new Set();
  ws.clientIp = getClientIp(req);
  ws.isAlive = true;

  ws.on("pong", () => {
    ws.isAlive = true;
  });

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

      if (!["client", "admin", "viewer"].includes(data.role)) {
        return send(ws, {
          type: "error",
          message: "Invalid role"
        });
      }

      if (data.role === "admin" && !safeTokenCompare(data.token, ADMIN_TOKEN)) {
        send(ws, {
          type: "error",
          message: "Admin authentication failed"
        });
        ws.close(1008, "Authentication failed");
        return;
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
      if (ws.role !== "admin" && ws.role !== "viewer") return;

      if (typeof data.targetId !== "string" ||
          !/^[A-F0-9]{10}$/.test(data.targetId) ||
          typeof data.password !== "string" ||
          !/^\d{6}$/.test(data.password)) {
        return send(ws, {
          type: "error",
          message: "Enter a valid Computer ID and 6-digit password."
        });
      }

      if (!allowAdminRequest(ws.clientIp)) {
        return send(ws, {
          type: "error",
          message: "Too many connection attempts from this network. Please wait one minute."
        });
      }

      const client = clients.get(data.targetId);

      if (!client || client.readyState !== WebSocket.OPEN) {
        return send(ws, {
          type: "error",
          message: "Computer is offline"
        });
      }

      if (Date.now() > client.passwordExpiresAt || !client.oneTimePassword) {
        return send(ws, {
          type: "error",
          message: "One-time password expired or already used. Ask the client to reconnect."
        });
      }

      if (!safeTokenCompare(data.password, client.oneTimePassword)) {
        return send(ws, {
          type: "error",
          message: "Invalid one-time password"
        });
      }

      if (client.sessionId) {
        return send(ws, { type: "error", message: "This computer is already in an active session." });
      }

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
        refreshClientPassword(request.client);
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
      if (ws.role !== "client" || typeof data.requestId !== "string") return;

      const request = pending.get(data.requestId);
      if (!request || request.client !== ws) return;

      clearTimeout(request.timeout);
      pending.delete(data.requestId);

      if (data.type === "reject") {
        send(request.admin, { type: "rejected" });
        refreshClientPassword(ws);
        return;
      }

      if (request.admin.readyState !== WebSocket.OPEN || ws.sessionId) {
        send(ws, { type: "connection_request_expired", requestId: data.requestId });
        refreshClientPassword(ws);
        return;
      }

      const sessionId = crypto.randomUUID();

      sessions.set(sessionId, {
        admin: request.admin,
        client: ws,
        controlEnabled: false,
        controlRequestPending: false,
        controlRequestTimer: null
      });

      ws.sessionId = sessionId;
      request.admin.sessions.add(sessionId);

      send(ws, { type: "accepted", sessionId });
      send(request.admin, { type: "accepted", sessionId, clientId: ws.id });

      return;
    }

    const session = getSessionForMessage(ws, data);
    if (!session) return;

    const sessionId = [...sessions.entries()].find(([, value]) => value === session)?.[0];
    if (!sessionId) return;

    if (data.type === "control_request") {
      if (ws.role !== "admin" || ws !== session.admin ||
          session.controlEnabled || session.controlRequestPending) return;

      session.controlRequestPending = true;
      send(session.client, {
        type: "control_permission_request",
        adminId: ws.id
      });

      session.controlRequestTimer = setTimeout(() => {
        session.controlRequestPending = false;
        session.controlRequestTimer = null;
        send(session.admin, { type: "control_permission_timeout", sessionId });
        send(session.client, { type: "control_permission_expired", sessionId });
      }, CONTROL_REQUEST_TTL_MS);

      return;
    }

    if (data.type === "control_permission") {
      if (ws !== session.client || typeof data.allowed !== "boolean") return;

      if (data.allowed === true && !session.controlRequestPending) {
        send(session.client, { type: "control_permission_expired", sessionId });
        return;
      }

      if (session.controlRequestTimer) {
        clearTimeout(session.controlRequestTimer);
        session.controlRequestTimer = null;
      }

      session.controlRequestPending = false;
      session.controlEnabled = data.allowed;

      send(session.admin, {
        type: "control_permission",
        allowed: session.controlEnabled,
        sessionId
      });
      send(session.client, {
        type: "control_permission_result",
        allowed: session.controlEnabled,
        sessionId
      });

      return;
    }

    if (data.type === "remote_input") {
      if (ws.role !== "admin" || ws !== session.admin ||
          !session.controlEnabled || !validRemoteInput(data.payload)) return;

      send(session.client, {
        type: "remote_input",
        payload: data.payload,
        sessionId
      });

      return;
    }

    if (["offer", "answer", "ice"].includes(data.type)) {
      if (data.payload === undefined || data.payload === null) return;

      const peer = session.admin === ws
        ? session.client
        : session.admin;

      send(peer, {
        type: data.type,
        payload: data.payload,
        sessionId
      });

      return;
    }

    if (data.type === "disconnect") {
      removeSession(sessionId);
    }
  });

  ws.on("close", () => {
    if (ws.id && clients.get(ws.id) === ws) {
      clients.delete(ws.id);
    }

    for (const [id, request] of pending) {
      if (request.admin === ws || request.client === ws) {
        clearTimeout(request.timeout);
        pending.delete(id);
        if (request.admin === ws) refreshClientPassword(request.client);
      }
    }

    if (ws.role === "admin" || ws.role === "viewer") {
      for (const sessionId of [...ws.sessions]) removeSession(sessionId);
    } else if (ws.sessionId) {
      removeSession(ws.sessionId);
    }
  });

  ws.on("error", (error) => {
    console.error("WebSocket error:", error.message);
  });
});

server.listen(PORT, "0.0.0.0", () => {
  const address = server.address();
  const actualPort = address && typeof address === "object" ? address.port : PORT;
  console.log("REMOTE EYE Server running on port " + actualPort);
});
