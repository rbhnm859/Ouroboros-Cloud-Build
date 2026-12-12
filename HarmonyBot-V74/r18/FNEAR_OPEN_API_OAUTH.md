# FxPro Demo Open API

Use the existing HarmonyBot Historical Market Research application after Spotware approves it. Use a trusted Windows user session with a local browser, Python 3.10 or newer and `websockets==16.0`. This branch changes the research tools only. It does not deploy a service or grant any access.

## Owner-only bootstrap

1. In the approval portal, use the official Playground with `accounts`. Select the single existing FxPro Demo account. The approval and selection happen under the owner's control. Run `python HarmonyBot-V74/r18/fnear_open_api_oauth.py playground-check` on the trusted machine to verify the token against the Demo API. Enter credentials only at the hidden local prompts. This check keeps the test token in process memory and leaves the formal vault unchanged.
2. Register the exact formal URI `http://127.0.0.1:17643/harmonybot/oauth/callback` in the same application. The browser and listener must run on the same machine. Run `python HarmonyBot-V74/r18/fnear_open_api_oauth.py authorize` directly in the owner's terminal, outside chat and recording tools. Select only FxPro Demo and accept read-only access. The listener requires an exact loopback host, a one-use authorization code and a matching OAuth `state`. If the provider does not return the state, stop and verify provider support before proceeding.
3. Open a new terminal as the same Windows user. Run `python HarmonyBot-V74/r18/fnear_open_api_oauth.py verify`. A success receipt verifies view scope, exactly one intended FxPro Demo USD 1:500 account and the broker's XAUUSD symbol lookup. It omits account identifiers and secrets. For a planned rotation test with a reachable API and writable vault, run the same command using `refresh`, then rerun `verify` in a new process. The refresh command replaces the pair together and checks the reopened record. If Spotware rotates the pair but a host failure prevents saving it, owner reauthorization may be needed.

## Work/Codex execution entry

Pin this branch's reviewed commit and use a terminal attached to the existing trusted Windows host under the same user account. Dispatch only the command with `verify` for ordinary GPT-assisted authorization checks. The command has no argument to select a different API host, account, symbol or scope. Start authorization and planned refresh from the owner terminal. Credentials are current-user DPAPI-protected under `%LOCALAPPDATA%\HarmonyBot\OpenAPI`; do not sync or upload that directory. Do not export raw vault contents, token endpoint traces, authentication tabs, or browser history.

The `sample --output <private-encrypted-cms-path>` mode is limited to the published five-minute DEV research sample. Use it only after the recipient's existing key, retention authorization and restore path are verified. This mode never requests warmup or locked years. Review the encrypted output's completeness and restore it before expanding acquisition or starting any native replay.
