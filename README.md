# REMOTE EYE

REMOTE EYE is a Windows remote desktop application with separate Admin and Client launchers.

**Browser page note:** `client.html` is an interface preview only. It generates a local demo ID and does not connect to the signaling server. Real remote sessions require the Windows Client and Admin applications.

## Security model

1. The Client registers and displays a Computer ID and a six-digit one-time password.
2. The one-time password expires after five minutes and is consumed by a connection request.
3. The Client user must explicitly approve each connection.
4. Screen sharing requires a separate local approval.
5. Mouse and keyboard control requires another separate approval.
6. The Client can revoke control at any time. Held keyboard keys are released on revoke, disconnect, or cleanup.
7. Admin connections require the server-side `ADMIN_TOKEN`. The token is never committed to this repository.
8. The signaling server validates remote input and rate-limits connection attempts by source IP.

## Build

The GitHub Actions workflow builds the Windows application, publishes separate Admin and Client launchers, creates the Windows installer, and runs signaling-server tests.

Artifacts are attached to successful runs of **REMOTE EYE Build** in the Actions tab.

## Signaling server deployment

The repository includes a Render Blueprint in `render.yaml`.

1. Sign in to Render and choose **New + → Blueprint**.
2. Select this GitHub repository and deploy the `render.yaml` blueprint.
3. Render creates the signaling service and generates an `ADMIN_TOKEN` secret.
4. Copy the generated service URL. The application needs the secure WebSocket address: `wss://YOUR-SERVICE.onrender.com`.
5. In both Admin and Client applications, replace the placeholder server URL with that address.
6. In the Admin application, enter the generated `ADMIN_TOKEN`. The Client application does not need this token.
7. Confirm the service health endpoint returns `{"status":"healthy"}`.

The included blueprint uses Render's free plan for initial evaluation. Free instances may sleep when idle and may not be suitable for continuous remote access. An always-on paid instance may be required for dependable availability.

Do not publish or share the Admin Token. If it is exposed, rotate it in the hosting provider's environment settings.

## Important WebRTC note

The current peer connection configuration uses Google's public STUN service. STUN-only connectivity may fail when either computer is behind restrictive NAT or firewalls. A production deployment intended to work across all networks should add a managed or self-hosted TURN relay and inject its credentials securely through environment variables. No TURN credentials are stored in this repository.

## End-to-end testing required

A successful CI build proves that the code compiles and the signaling tests pass; it does not prove that screen capture and WebRTC video work between two physical computers on different networks.

Before treating a release as production-ready, test on two Windows PCs:
- Client registration and OTP expiry/use
- Invalid Admin token rejection
- Connection approval and rejection
- Screen-sharing approval and denial
- Video streaming over the intended networks
- Separate mouse/keyboard approval and revocation
- Mouse movement, clicks, scrolling, and keyboard input
- Key release after revoke, disconnect, and Admin window focus loss
- Reconnection after a dropped network

## Privacy

The Client should only be used with the knowledge and explicit consent of the person using that computer. Do not use it for hidden or unattended access.
