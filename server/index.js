
const express = require("express");
const http = require("http");
const crypto = require("crypto");
const { WebSocketServer, WebSocket } = require("ws");

const app = express();
const server = http.createServer(app);
const wss = new WebSocketServer({ server });

const clients = new Map();
const pending = new Map();
const sessions = new Map();

const PORT = process.env.PORT || 10000;

app.get("/", (req, res) => {
  res.json({
    name: "REMOT EYE",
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

function removeSession(sessionId) {
  const session = sessions.get(sessionId);
  if (!session) return;

  send(session.admin, {
    type: "disconnected",
    message: "Client disconnected"
  });

  send(session.client, {
    type: "disconnected",
    message: "Admin disconnected"
  });

  sessions.delete(sessionId);
}

wss.on("connection", (ws) => {
  ws.role = null;
  ws.id = null;
  ws.sessionId = null;

  send(ws, {
    type: "connected",
    message: "Welcome to REMOT EYE Server"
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

    // Register a computer or admin
    if (data.type === "register") {
      if (ws.role) return;

      if (!["client", "admin"].includes(data.role)) {
        return send(ws, {
          type: "error",
          message: "Invalid role"
        });
      }

      ws.role = data.role;
      ws.id = makeId();

      if (data.role === "client") {
        clients.set(ws.id, ws);
      }

      send(ws, {
        type: "registered",
        id: ws.id,
        role: ws.role
      });

      return;
    }

    // Admin requests a connection
    if (data.type === "request") {
      if (ws.role !== "admin") return;

      const client = clients.get(data.targetId);

      if (!client || client.readyState !== WebSocket.OPEN) {
        return send(ws, {
          type: "error",
          message: "Computer is offline"
        });
      }

      const requestId = crypto.randomUUID();

      pending.set(requestId, {
        admin: ws,
        client: client
      });

      send(client, {
        type: "connection_request",
        requestId: requestId,
        adminId: ws.id
      });

      send(ws, {
        type: "request_sent",
        requestId: requestId
      });

      return;
    }

    // Client accepts or rejects
    if (
      data.type === "accept" ||
      data.type === "reject"
    ) {
      if (ws.role !== "client") return;

      const request = pending.get(data.requestId);

      if (!request || request.client !== ws) return;

      pending.delete(data.requestId);

      if (data.type === "reject") {
        send(request.admin, {
          type: "rejected"
        });
        return;
      }

      const sessionId = crypto.randomUUID();

      sessions.set(sessionId, {
        admin: request.admin,
        client: ws
      });

      ws.sessionId = sessionId;
      request.admin.sessionId = sessionId;

      send(ws, {
        type: "accepted",
        sessionId: sessionId
      });

      send(request.admin, {
        type: "accepted",
        sessionId: sessionId
      });

      return;
    }

    // Relay WebRTC signaling only to approved peers
    if (["offer", "answer", "ice"].includes(data.type)) {
      const session = sessions.get(ws.sessionId);

      if (!session) return;

      const peer =
        session.admin === ws
          ? session.client
          : session.admin;

      send(peer, {
        type: data.type,
        payload: data.payload
      });

      return;
    }

    // End session
    if (data.type === "disconnect") {
      if (ws.sessionId) {
        removeSession(ws.sessionId);
      }
    }
  });

  ws.on("close", () => {
    if (ws.id && clients.get(ws.id) === ws) {
      clients.delete(ws.id);
    }

    for (const [id, request] of pending) {
      if (request.admin === ws || request.client === ws) {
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
  console.log("REMOT EYE Server running on port " + PORT);
});

