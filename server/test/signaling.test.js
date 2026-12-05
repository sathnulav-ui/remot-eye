const { spawn } = require("node:child_process");
const path = require("node:path");
const { once } = require("node:events");
const test = require("node:test");
const assert = require("node:assert/strict");
const WebSocket = require("ws");

const serverDirectory = path.join(__dirname, "..");
let serverProcess;
let serverUrl;

function waitForMessage(socket, predicate, timeoutMs = 3000) {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => {
      socket.off("message", onMessage);
      reject(new Error("Timed out waiting for WebSocket message"));
    }, timeoutMs);

    function onMessage(raw) {
      let message;
      try {
        message = JSON.parse(raw.toString());
      } catch {
        return;
      }

      if (!predicate(message)) return;
      clearTimeout(timer);
      socket.off("message", onMessage);
      resolve(message);
    }

    socket.on("message", onMessage);
  });
}

async function connectRegistered(role, token) {
  const socket = new WebSocket(serverUrl);
  await once(socket, "open");

  const registered = waitForMessage(
    socket,
    (message) => message.type === "registered"
  );

  socket.send(JSON.stringify({
    type: "register",
    role,
    ...(role === "admin" ? { token } : {})
  }));

  const result = await registered;
  return { socket, result };
}

async function expectNoMessage(socket, predicate, durationMs = 250) {
  let received = false;

  const listener = (raw) => {
    try {
      if (predicate(JSON.parse(raw.toString()))) received = true;
    } catch {
      // Ignore malformed messages in this assertion helper.
    }
  };

  socket.on("message", listener);
  await new Promise((resolve) => setTimeout(resolve, durationMs));
  socket.off("message", listener);

  assert.equal(received, false, "Unexpected WebSocket message was received");
}

test("signaling server enforces approval, permissions, validation and limits", async (t) => {
  await t.test("start isolated server", async () => {
    serverProcess = spawn(process.execPath, ["index.js"], {
      cwd: serverDirectory,
      env: {
        ...process.env,
        PORT: "0",
        ADMIN_TOKEN: "test-admin-token",
        TRUST_PROXY: "false"
      },
      stdio: ["ignore", "pipe", "pipe"]
    });

    let output = "";
    serverUrl = await new Promise((resolve, reject) => {
      const timer = setTimeout(() => reject(new Error("Server did not start")), 8000);

      serverProcess.stdout.on("data", (chunk) => {
        output += chunk.toString();
        const match = output.match(/running on port (\d+)/);
        if (match) {
          clearTimeout(timer);
          resolve("ws://127.0.0.1:" + match[1]);
        }
      });

      serverProcess.stderr.on("data", (chunk) => {
        output += chunk.toString();
      });

      serverProcess.once("error", (error) => {
        clearTimeout(timer);
        reject(error);
      });

      serverProcess.once("exit", (code) => {
        clearTimeout(timer);
        reject(new Error("Server exited early (" + code + "): " + output));
      });
    });
  });

  await t.test("reject invalid admin token", async () => {
    const socket = new WebSocket(serverUrl);
    await once(socket, "open");
    const error = waitForMessage(socket, (message) => message.type === "error");
    socket.send(JSON.stringify({ type: "register", role: "admin", token: "wrong" }));
    const result = await error;
    assert.match(result.message, /authentication failed/i);
    socket.terminate();
  });

  const client = await connectRegistered("client");
  const admin = await connectRegistered("admin", "test-admin-token");

  try {
    await t.test("reject invalid one-time password", async () => {
      const error = waitForMessage(admin.socket, (message) => message.type === "error");
      admin.socket.send(JSON.stringify({
        type: "request",
        targetId: client.result.id,
        password: "111111"
      }));
      const result = await error;
      assert.match(result.message, /invalid one-time password/i);
    });

    await t.test("refresh one-time password after client rejects a request", async () => {
      const clientRequest = waitForMessage(
        client.socket,
        (message) => message.type === "connection_request"
      );
      const adminSent = waitForMessage(
        admin.socket,
        (message) => message.type === "request_sent"
      );

      admin.socket.send(JSON.stringify({
        type: "request",
        targetId: client.result.id,
        password: client.result.oneTimePassword
      }));

      const [request] = await Promise.all([clientRequest, adminSent]);
      const refreshed = waitForMessage(
        client.socket,
        (message) => message.type === "credentials_refreshed"
      );
      const rejected = waitForMessage(
        admin.socket,
        (message) => message.type === "rejected"
      );

      client.socket.send(JSON.stringify({
        type: "reject",
        requestId: request.requestId
      }));

      const [credentials] = await Promise.all([refreshed, rejected]);
      assert.equal(credentials.id, client.result.id);
      assert.match(credentials.oneTimePassword, /^\d{6}$/);
      assert.notEqual(credentials.oneTimePassword, client.result.oneTimePassword);
      assert.equal(credentials.passwordExpiresInSeconds, 300);
      client.result.oneTimePassword = credentials.oneTimePassword;
    });

    await t.test("require client approval before opening session", async () => {
      const clientRequest = waitForMessage(
        client.socket,
        (message) => message.type === "connection_request"
      );
      const adminSent = waitForMessage(
        admin.socket,
        (message) => message.type === "request_sent"
      );

      admin.socket.send(JSON.stringify({
        type: "request",
        targetId: client.result.id,
        password: client.result.oneTimePassword
      }));

      const [request] = await Promise.all([clientRequest, adminSent]);
      assert.ok(request.requestId);

      const clientAccepted = waitForMessage(
        client.socket,
        (message) => message.type === "accepted"
      );
      const adminAccepted = waitForMessage(
        admin.socket,
        (message) => message.type === "accepted"
      );

      client.socket.send(JSON.stringify({
        type: "accept",
        requestId: request.requestId
      }));

      const [clientSession, adminSession] = await Promise.all([
        clientAccepted,
        adminAccepted
      ]);
      assert.equal(clientSession.sessionId, adminSession.sessionId);
    });

    await t.test("require separate control permission and validate input", async () => {
      const prompt = waitForMessage(
        client.socket,
        (message) => message.type === "control_permission_request"
      );
      admin.socket.send(JSON.stringify({ type: "control_request" }));
      await prompt;

      const allowed = waitForMessage(
        admin.socket,
        (message) => message.type === "control_permission" && message.allowed === true
      );
      const clientAllowed = waitForMessage(
        client.socket,
        (message) => message.type === "control_permission_result" && message.allowed === true
      );
      client.socket.send(JSON.stringify({
        type: "control_permission",
        allowed: true
      }));
      await Promise.all([allowed, clientAllowed]);

      const invalidInputCheck = expectNoMessage(
        client.socket,
        (message) => message.type === "remote_input"
      );
      admin.socket.send(JSON.stringify({
        type: "remote_input",
        payload: { action: "mouse_move", x: 2, y: 0.5 }
      }));
      await invalidInputCheck;

      const validInput = waitForMessage(
        client.socket,
        (message) => message.type === "remote_input"
      );
      admin.socket.send(JSON.stringify({
        type: "remote_input",
        payload: { action: "mouse_move", x: 0.5, y: 0.5 }
      }));
      const forwarded = await validInput;
      assert.equal(forwarded.payload.action, "mouse_move");

      const revoked = waitForMessage(
        admin.socket,
        (message) => message.type === "control_permission" && message.allowed === false
      );
      const clientRevoked = waitForMessage(
        client.socket,
        (message) => message.type === "control_permission_result" && message.allowed === false
      );
      client.socket.send(JSON.stringify({
        type: "control_permission",
        allowed: false
      }));
      await Promise.all([revoked, clientRevoked]);

      const revokedInputCheck = expectNoMessage(
        client.socket,
        (message) => message.type === "remote_input"
      );
      admin.socket.send(JSON.stringify({
        type: "remote_input",
        payload: { action: "key_down", key: 65 }
      }));
      await revokedInputCheck;
    });

    await t.test("allow a browser viewer to connect with the client OTP, view signaling only, and disconnect", async () => {
      const browserHost = await connectRegistered("client");
      const viewer = await connectRegistered("viewer");

      try {
        assert.equal(viewer.result.role, "viewer");

        const hostRequest = waitForMessage(
          browserHost.socket,
          (message) => message.type === "connection_request"
        );
        const viewerSent = waitForMessage(
          viewer.socket,
          (message) => message.type === "request_sent"
        );

        viewer.socket.send(JSON.stringify({
          type: "request",
          targetId: browserHost.result.id,
          password: browserHost.result.oneTimePassword
        }));

        const [request] = await Promise.all([hostRequest, viewerSent]);
        assert.ok(request.requestId);

        const hostAccepted = waitForMessage(
          browserHost.socket,
          (message) => message.type === "accepted"
        );
        const viewerAccepted = waitForMessage(
          viewer.socket,
          (message) => message.type === "accepted"
        );

        browserHost.socket.send(JSON.stringify({
          type: "accept",
          requestId: request.requestId
        }));

        const [hostSession, viewerSession] = await Promise.all([
          hostAccepted,
          viewerAccepted
        ]);
        assert.equal(hostSession.sessionId, viewerSession.sessionId);

        const forwardedOffer = waitForMessage(
          browserHost.socket,
          (message) => message.type === "offer"
        );
        viewer.socket.send(JSON.stringify({
          type: "offer",
          payload: { type: "offer", sdp: "browser-viewer-test" }
        }));
        const offer = await forwardedOffer;
        assert.equal(offer.payload.sdp, "browser-viewer-test");

        const controlPromptCheck = expectNoMessage(
          browserHost.socket,
          (message) => message.type === "control_permission_request"
        );
        viewer.socket.send(JSON.stringify({ type: "control_request" }));
        await controlPromptCheck;

        const remoteInputCheck = expectNoMessage(
          browserHost.socket,
          (message) => message.type === "remote_input"
        );
        viewer.socket.send(JSON.stringify({
          type: "remote_input",
          payload: { action: "mouse_move", x: 0.5, y: 0.5 }
        }));
        await remoteInputCheck;

        const hostDisconnected = waitForMessage(
          browserHost.socket,
          (message) => message.type === "disconnected"
        );
        const viewerDisconnected = waitForMessage(
          viewer.socket,
          (message) => message.type === "disconnected"
        );
        viewer.socket.send(JSON.stringify({ type: "disconnect" }));
        await Promise.all([hostDisconnected, viewerDisconnected]);
      } finally {
        browserHost.socket.terminate();
        viewer.socket.terminate();
      }
    });

    await t.test("apply per-IP request rate limit", async () => {
      let offlineResponses = 0;
      let limitedResponses = 0;

      for (let i = 0; i < 10; i++) {
        const response = waitForMessage(admin.socket, (message) => message.type === "error");
        admin.socket.send(JSON.stringify({
          type: "request",
          targetId: "FFFFFFFFFF",
          password: "000000"
        }));
        const result = await response;

        if (/offline/i.test(result.message)) offlineResponses++;
        if (/too many connection attempts/i.test(result.message)) {
          limitedResponses++;
        }
      }

      assert.ok(offlineResponses > 0, "Expected offline responses before rate limit");
      assert.ok(limitedResponses > 0, "Expected requests to be rate limited");
    });

    await t.test("disconnect closes the session on both ends", async () => {
      const clientDisconnected = waitForMessage(
        client.socket,
        (message) => message.type === "disconnected"
      );
      const adminDisconnected = waitForMessage(
        admin.socket,
        (message) => message.type === "disconnected"
      );
      admin.socket.send(JSON.stringify({ type: "disconnect" }));
      await Promise.all([clientDisconnected, adminDisconnected]);
    });


  } finally {
    client.socket.terminate();
    admin.socket.terminate();
  }
});

test.after(() => {
  if (serverProcess && !serverProcess.killed) {
    serverProcess.kill();
  }
});
