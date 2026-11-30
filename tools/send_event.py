"""Simulates an external source (stdlib only): signs a payload with HMAC-SHA256 and posts it to the Agent.

Usage:
    python tools/send_event.py                 # sensor alarm
    python tools/send_event.py --kind manual   # manual report
    python tools/send_event.py --bad-signature # expect 401
    python tools/send_event.py --insecure      # skip TLS verification (dev certificate not trusted by Python)
"""
import argparse
import hashlib
import hmac
import json
import random
import ssl
import time
import urllib.error
import urllib.request
from datetime import datetime, timezone

SOURCES = {
    "sensor": ("sensor-north", "DEV-ONLY-sensor-north-secret"),
    "manual": ("manual-portal", "DEV-ONLY-manual-portal-secret"),
}


def build_payload(kind: str) -> dict:
    if kind == "sensor":
        return {
            "alarmId": f"A-{random.randint(1, 99999)}",
            "sensorId": "S-17",
            "measurement": "Pressure",
            "value": 9.4,
            "threshold": 7.5,
            "unit": "bar",
            "site": "Pump station 3",
            "lat": 32.08,
            "lng": 34.78,
            "timestamp": datetime.now(timezone.utc).isoformat(),
        }
    return {
        "externalId": f"M-{random.randint(1, 99999)}",
        "title": "Water leak reported by resident",
        "description": "Water flowing from the main pipe near the entrance",
        "location": "Herzl St 10, Tel Aviv",
        "priority": "Medium",
    }


def sign(secret: str, timestamp: str, body: bytes) -> str:
    digest = hmac.new(secret.encode(), timestamp.encode() + b"." + body, hashlib.sha256).hexdigest()
    return f"sha256={digest}"


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--kind", choices=SOURCES.keys(), default="sensor")
    parser.add_argument("--agent-url", default="https://localhost:7101")
    parser.add_argument("--bad-signature", action="store_true")
    parser.add_argument("--insecure", action="store_true")
    args = parser.parse_args()

    source_id, secret = SOURCES[args.kind]
    body = json.dumps(build_payload(args.kind), separators=(",", ":")).encode()
    timestamp = str(int(time.time()))
    signature = "sha256=" + "0" * 64 if args.bad_signature else sign(secret, timestamp, body)

    request = urllib.request.Request(
        f"{args.agent_url}/ingest/{source_id}",
        data=body,
        method="POST",
        headers={
            "Content-Type": "application/json",
            "X-Source-Timestamp": timestamp,
            "X-Source-Signature": signature,
        },
    )
    context = ssl._create_unverified_context() if args.insecure else ssl.create_default_context()
    print(f"POST {request.full_url}\n{body.decode()}")
    try:
        with urllib.request.urlopen(request, context=context) as response:
            print(response.status, response.read().decode())
    except urllib.error.HTTPError as e:
        print("Request failed:", e.code, e.read().decode())


if __name__ == "__main__":
    main()
