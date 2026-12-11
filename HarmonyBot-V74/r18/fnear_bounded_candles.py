"""Single official CLI candles request. Raw output is only exported encrypted."""
import base64
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tarfile
from tempfile import TemporaryDirectory

TOOLS = Path(__file__).resolve().parents[2] / "HarmonyBot-V71" / "tools"
sys.path.insert(0, str(TOOLS))
from probe_v73_r4 import IMAGE, native

out = Path(sys.argv[1])
out.mkdir(parents=True, exist_ok=False)
certificate = Path(__file__).with_name("FNEAR_DEV_CUSTODY_PUBLIC.pem")
receipt = {"source": "FxPro Demo cTrader CLI", "image": IMAGE, "symbol": "XAUUSD",
           "period": "m1", "from_utc": "2020-07-13T00:00:00Z",
           "to_exclusive_utc": "2020-07-15T00:00:00Z", "status": "BLOCKED",
           "run": os.environ.get("GITHUB_RUN_ID"), "source_sha": os.environ.get("GITHUB_SHA")}
try:
    with TemporaryDirectory() as tmp:
        root = Path(tmp)
        credentials = [os.environ.get(k) for k in ("CTRADER_CTID", "CTRADER_PASSWORD", "CTRADER_ACCOUNT")]
        if not all(credentials):
            raise SystemExit("Demo credentials unavailable")
        ctid, password, account = credentials
        password_file = root / "password"
        with os.fdopen(os.open(password_file, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600), "w") as stream:
            stream.write(password)
        docker = ["docker", "run", "--rm", "--mount",
                  f"type=bind,src={password_file},dst=/password,readonly", IMAGE]
        auth = [f"--ctid={ctid}", "--pwd-file=/password"]
        rc, stdout, _ = native([*docker, "accounts", *auth], timeout=55)
        try:
            matches = [r for r in json.loads(stdout) if account in (str(r.get("Number")), str(r.get("Id")))]
        except (ValueError, TypeError, AttributeError):
            matches = []
        if rc or len(matches) != 1:
            raise SystemExit("Demo account could not be verified")
        selected = matches[0]
        if not (str(selected.get("Broker", "")).lower() == "fxpro" and selected.get("Live") is False
                and selected.get("DepositCurrency") == "USD" and str(selected.get("Leverage")) == "500"):
            raise SystemExit("FxPro Demo account contract mismatch")
        receipt["demo_contract_verified"] = True
        # The official CLI sets the upper candles date to UTC midnight.
        rc, stdout, stderr = native([*docker, "candles", *auth, f"--account={selected['Number']}",
                                     "-q", "--symbol=XAUUSD", "--period=m1",
                                     "--from=2020-07-13", "--to=2020-07-15"], timeout=90)
        receipt.update(exit=rc, lines=len(stdout.splitlines()), status="CAPTURED_UNVALIDATED" if rc == 0 else "FAIL")
        raw = {"candles.stdout": stdout.encode(), "candles.stderr": stderr.encode()}
        receipt["raw_sha256"] = {name: hashlib.sha256(blob).hexdigest() for name, blob in raw.items()}
        for name, blob in raw.items():
            (root / name).write_bytes(blob)
        archive = root / "receipt.tar.gz"
        with tarfile.open(archive, "w:gz") as tar:
            for name in raw:
                tar.add(root / name, arcname=name)
        encrypted = out / "receipt.cms"
        subprocess.run(["openssl", "cms", "-encrypt", "-binary", "-aes-256-gcm",
                        "-in", str(archive), "-outform", "DER", "-out", str(encrypted),
                        str(certificate)], check=True)
        blob = encrypted.read_bytes()
        receipt["encrypted_sha256"] = hashlib.sha256(blob).hexdigest()
        # The encrypted payload also survives artifact download restrictions.
        if len(blob) <= 262144:
            encoded = base64.b64encode(blob).decode()
            for i in range(0, len(encoded), 3000):
                print("FNEAR_CMS " + encoded[i:i+3000], flush=True)
        if rc:
            raise SystemExit("bounded candles command failed")
finally:
    (out / "request.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(receipt), flush=True)
