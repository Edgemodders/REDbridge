"""A check of the Linux key store (keys.* on the Secret Service), for a desktop session (docs/linux.md).

    python3 -I tools/linux/keys-check.py <publish folder>

Uses the login keyring of the user running it, but only throwaway services named
redbridge-check-<random>, each removed at the end, and a scratch folder for used-by.json: the
player's own keys are never read, written or printed. Needs a running Secret Service (GNOME Keyring
or KWallet), so it is not part of CI. Exits non-zero when a check fails.
"""
import json, os, secrets, shutil, subprocess, sys, tempfile

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
from smoke import Bridge  # noqa: E402

fails = 0


def ok(cond, what):
    global fails
    print(("PASS " if cond else "FAIL ") + what)
    if not cond:
        fails += 1


class KeyBridge(Bridge):
    def __init__(self, exe, args, env):
        self.p = subprocess.Popen([exe, *args], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, env=env)
        self.n = 0

    def error(self, method, **params):
        try:
            self.call(method, **params)
            return None
        except RuntimeError as e:
            return str(e)


def main():
    exe = os.path.join(os.path.abspath(sys.argv[1]), "REDbridge")
    scratch = tempfile.mkdtemp(prefix="redbridge-keys-check-")
    env = {k: v for k, v in os.environ.items() if not k.endswith("_API_KEY")}
    env["EDGEMODDERS_KEYS_DIR"] = scratch
    a, b = (f"redbridge-check-{secrets.token_hex(4)}" for _ in range(2))
    key1, key2, key3 = (f"test-{secrets.token_hex(16)}" for _ in range(3))

    off = KeyBridge(exe, [], env)
    ok("--keys" in (off.error("keys.list") or ""), "without --keys the key methods are refused")
    off.close()

    br = KeyBridge(exe, ["--keys"], env)
    try:
        before = br.call("keys.list")
        ok(all(i["service"] != a for i in before), "keys.list answers, without the test service")
        ok(br.call("keys.get", service=a)["key"] is None, "an unset service has no key")
        info = br.call("keys.set", service=a, key=key1)
        ok(info["set"] and info["source"] == "file" and info["last4"] == key1[-4:] and info["updated"], "keys.set: set, from the store, its last 4, a saved time")
        got = br.call("keys.get", service=a, tool="keys-check")
        ok(got["key"] == key1 and got["source"] == "file" and not got["unreadable"], "keys.get gives the key back")
        info = br.call("keys.info", service=a)
        ok([u["tool"] for u in info["usedBy"]] == ["keys-check"], "the read is in used-by.json")
        ok(os.path.isfile(os.path.join(scratch, "used-by.json")) and not any(f.endswith(".txt") for f in os.listdir(scratch)), "only used-by.json is in the folder, no key file")
        ok(any(i["service"] == a for i in br.call("keys.list")), "keys.list shows a service of its own from the store")
        br.call("keys.set", service=a, key=key2)
        ok(br.call("keys.get", service=a)["key"] == key2, "a second keys.set replaces the key")

        other = KeyBridge(exe, ["--keys"], env)
        ok(other.call("keys.get", service=a)["key"] == key2, "another REDbridge reads the same key")
        other.call("keys.set", service=b, key=key3)
        other.close()
        ok(br.call("keys.get", service=b)["key"] == key3, "a key set by another REDbridge is read at once")

        envd = dict(env)
        envd[a.upper().replace("-", "_") + "_API_KEY"] = "from-env"
        withenv = KeyBridge(exe, ["--keys"], envd)
        got = withenv.call("keys.get", service=a)
        ok(got["key"] == "from-env" and got["source"] == "env", "the environment variable wins")
        withenv.close()

        ok("start with sk-ant-" in (br.error("keys.set", service="anthropic", key="nope") or ""), "a key without its service's start is refused (nothing stored)")
        ok("no spaces" in (br.error("keys.set", service=a, key="two words") or ""), "a key with a space is refused")
        ok("service id" in (br.error("keys.get", service="Bad Id") or ""), "a bad service id is refused")

        ok(br.call("keys.delete", service=a) is True, "keys.delete removes it")
        ok(br.call("keys.delete", service=a) is False, "a second keys.delete finds nothing")
        info = br.call("keys.info", service=a)
        ok(not info["set"] and info["updated"] is None, "after delete, not set")
    finally:
        for s in (a, b):
            try:
                br.call("keys.delete", service=s)
            except Exception:
                pass
        left = [i["service"] for i in br.call("keys.list") if i["service"].startswith("redbridge-check-") and i["set"]]
        ok(not left, "no test service left in the keyring")
        br.close()
        shutil.rmtree(scratch, ignore_errors=True)

    print(f"{'keys check passed' if not fails else f'{fails} check(s) failed'}")
    sys.exit(1 if fails else 0)


if __name__ == "__main__":
    main()
