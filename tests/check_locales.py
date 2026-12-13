"""Check desktop resources, installer translations and README links offline."""
import json
import re
from collections import Counter
from pathlib import Path
from string import Formatter

ROOT = Path(__file__).resolve().parent.parent
CODES = "zh-CN en ru es pt-PT fr de ja ko zh-TW".split()


def unique_keys(pairs):
    if len(dict(pairs)) != len(pairs):
        raise ValueError("Repeated translation key")
    return dict(pairs)


def load(code):
    return json.loads((ROOT / "i18n" / (code + ".json")).read_text(encoding="utf-8-sig"),
                      object_pairs_hook=unique_keys)


def placeholders(text):
    return Counter(field for _, field, _, _ in Formatter().parse(text) if field is not None)


def check():
    original = load("en")
    assert sorted(p.stem for p in (ROOT / "i18n").glob("*.json")) == sorted(CODES)
    setup = (ROOT / "FeiTou.iss").read_text(encoding="utf-8-sig")
    messages = (ROOT / "installer/Messages.iss").read_text(encoding="utf-8-sig")
    readmes = [ROOT / ("README.md" if c == "zh-CN" else "docs/README." + c + ".md") for c in CODES]
    for code, doc in zip(CODES, readmes):
        entries = load(code)
        assert original.keys() == entries.keys(), (code, original.keys() ^ entries.keys())
        for key, text in entries.items():
            assert isinstance(text, str) and text.strip(), (code, key)
            assert placeholders(text) == placeholders(original[key]), (code, key)
            text.format("PC {0}", "transfer")
        iid = code.replace("-", "_")
        notice = "Notice." + code + ".txt"
        assert (ROOT / "installer" / notice).stat().st_size > 500
        assert any(('Name: "' + iid + '"') in ln and notice in ln for ln in setup.splitlines()), code
        custom = set(re.findall(r"^" + re.escape(iid) + r"\.([A-Za-z]+)=.+$", messages, re.M))
        assert custom == set(re.findall(r"^en\.([A-Za-z]+)=.+$", messages, re.M)) and custom, code
        body = doc.read_text(encoding="utf-8-sig")
        links = re.findall(r'\]\(([^)]+)\)|(?:src|href)="([^"]+)"', body)
        seen = set()
        for pair in links:
            target = next(s for s in pair if s).split("#", 1)[0]
            if not target or "://" in target:
                continue
            path = (doc.parent / target).resolve()
            assert ROOT in path.parents and path.exists(), (doc.name, target)
            seen.add(path)
        assert not set(readmes).difference(seen, {doc}), (doc.name, "Missing language links")
        print(f"{code:<6} {len(entries)} UI strings, {len(custom)} setup strings, README links OK")


if __name__ == "__main__":
    check()

