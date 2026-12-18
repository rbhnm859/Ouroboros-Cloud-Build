# FxPro Demo Open API

Use the existing HarmonyBot Historical Market Research application after Spotware approves it. Use a trusted Windows, Linux, or Android environment with Python 3.10 or newer and `websockets==16.0`. Windows uses DPAPI and Linux/Android uses the portable encrypted vault below. This branch changes the research tools only. It does not deploy a service or grant any access.

## Owner-only bootstrap

1. In the approval portal, use the official Playground with `accounts`. Select the single existing FxPro Demo account. The approval and selection happen under the owner's control. Run `python HarmonyBot-V74/r18/fnear_open_api_oauth.py playground-check` on the trusted machine to verify the token against the Demo API. Enter credentials only at the hidden local prompts. This check keeps the test token in process memory and leaves the formal vault unchanged.
2. Register the exact formal URI `http://127.0.0.1:17643/harmonybot/oauth/callback` in the same application. The browser and listener must run on the same machine. Run `python HarmonyBot-V74/r18/fnear_open_api_oauth.py authorize` directly in the owner's terminal, outside chat and recording tools. Select only FxPro Demo and accept read-only access. The listener requires an exact loopback host, a one-use authorization code and a matching OAuth `state`. If the provider does not return the state, stop and verify provider support before proceeding.
3. Open a new terminal as the same owner on the active vault host. Run `python HarmonyBot-V74/r18/fnear_open_api_oauth.py verify`. A success receipt verifies view scope, exactly one intended FxPro Demo USD 1:500 account and the broker's XAUUSD symbol lookup. It omits account identifiers and secrets. For a planned rotation test with a reachable API and writable vault, run the same command using `refresh`, then rerun `verify` in a new process. The refresh command replaces the pair together and checks the reopened record. If Spotware rotates the pair but a host failure prevents saving it, owner reauthorization may be needed.

## Work/Codex execution entry

Pin this branch's reviewed commit and use a terminal attached to the trusted host under the same owner account. Use `health-check` before authorization to confirm Windows DPAPI, public TLS connectivity and the Demo WebSocket without sending any API credentials. It reports credential presence and expiry status without rotating tokens. Dispatch only `health-check` and `verify` for ordinary GPT-assisted authorization checks. The command has no argument to select a different API host, account, symbol or scope. Start authorization and planned refresh from the owner terminal. The token endpoint connection retries only before sending the request, using bounded exponential backoff with jitter. Invalid grants require owner review. If the provider already revoked the stored grant, the owner can move the encrypted record aside on the same machine and start a new authorization. On Windows, credentials are current-user DPAPI-protected under `%LOCALAPPDATA%\HarmonyBot\OpenAPI`. On Linux and Android use the separate-passphrase vault and encrypted portable backups below. Do not export raw vault contents, token endpoint traces, authentication tabs, or browser history.

The `sample --output <private-encrypted-cms-path>` mode is limited to the published five-minute DEV research sample. Use it only after the recipient's existing key, retention authorization and restore path are verified. This mode never requests warmup or locked years. Review the encrypted output's completeness and restore it before expanding acquisition or starting any native replay.

## Android and Linux

Use the same command with Python 3.10+, `websockets==16.0`, and a supported
`cryptography` installation providing AES-GCM and scrypt. Android Termux uses
the owner browser on the phone and the already registered loopback URI
`http://127.0.0.1:17643/harmonybot/oauth/callback`. Keep Termux running while
confirming authorization in the phone browser. The Android/Linux vault is
outside the checkout in the owner's app-private home directory by default.
Use an independent random passphrase of at least 20 characters. Enter it in
the hidden owner prompt or supply it from a protected secret store under
`HARMONYBOT_VAULT_PASSPHRASE`. Keep the passphrase separate from the ciphertext.

For Codespaces, first verify the owner account's remaining free quota and a
hard stop on spending. Use the smallest free-eligible configuration and stop
it when idle. The forwarded port 17643 must be private. Use the public-facing
HTTPS address shown by GitHub, with an HTTP listener behind its TLS proxy.
Run `callback-uri --callback codespaces` to compute the exact URI to register
in the same cTrader application. Preserve the existing loopback URI. A new
Codespace can have a different endpoint and require a new registration.
The authorization command checks the forwarding visibility via GitHub CLI
before allowing the session and again before exchanging a code. Use the same
GitHub-authenticated browser for the start page, Spotware consent and callback.
Cancel if the consent page cannot isolate the intended FxPro Demo account.
An absent or mismatching OAuth state fails closed.

Use `authorize --callback codespaces --vault-dir <owner-private-persistent-path>`
only after verifying that the designated storage survives Codespace deletion.
The Codespace filesystem alone does not provide this guarantee. Use the same
vault path and a single active refresh writer. For disaster recovery use
`backup --output <owner-private-path>/oauth.aesgcm` with a new destination.
Transfer the encrypted file directly to a user-controlled private destination,
never a public repository or an Actions artifact. Keep the passphrase separate.
Restore using `restore --input <file>` with a new, empty private vault directory
and verify authorization afterward. Refresh may invalidate the previous pair,
so maintain a backup of the latest successful credential record. A backed-up
older rotation can require owner reauthorization.
