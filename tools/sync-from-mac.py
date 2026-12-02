#!/usr/bin/env python3
"""Takes what the Windows app shares with the Mac app, reading the Mac repo only.

- Cumba/Resources/BuiltInThemes.json -> src/Cumba/Assets/BuiltInThemes.json (as is)
- the two palm silhouettes (SVG) -> src/Cumba/Assets/Scenery/palms.json (their path data)
- the strings in tools/strings-keys.txt, from Localizable.xcstrings, plus
  tools/windows-strings.json -> src/Cumba/Assets/Strings.json

Format specifiers become .NET placeholders (%@, %lld, %1$@ -> {0}, ...). Every key must
have all five languages, or nothing is written.

  python3 tools/sync-from-mac.py [path to the Mac repo, default ../cumba]
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
MAC = pathlib.Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else ROOT.parent / "cumba"
ASSETS = ROOT / "src" / "Cumba" / "Assets"
LANGUAGES = ["en", "tr", "es", "es-419", "fr"]
SPECIFIER = re.compile(r"%(?:(\d+)\$)?(?:ll|l|h)?([@dDuUxXoOfFeEgGcCsSp%])")


PLACEHOLDER = re.compile(r"\{(\d+)\}")


def to_dotnet(text, placeholders=False):
    """Mac format string -> .NET composite format string.

    Windows strings may already hold .NET placeholders ({0}); with placeholders=True those
    stay as they are and only other braces are escaped.
    """
    kept = []
    if placeholders:
        def keep(match):
            kept.append(match.group(0))
            return "\0%d\0" % (len(kept) - 1)
        text = PLACEHOLDER.sub(keep, text)
    text = text.replace("{", "{{").replace("}", "}}")
    index = 0

    def replace(match):
        nonlocal index
        position, kind = match.group(1), match.group(2)
        if kind == "%":
            return "%"
        if position:
            return "{%d}" % (int(position) - 1)
        result = "{%d}" % index
        index += 1
        return result

    text = SPECIFIER.sub(replace, text)
    return re.sub(r"\0(\d+)\0", lambda m: kept[int(m.group(1))], text)


def unit_value(node):
    unit = node.get("stringUnit")
    return unit.get("value") if unit else None


def entry_for(key, record, language, source_language):
    """Text or plural forms of one key in one language; None when missing."""
    localization = record.get("localizations", {}).get(language)
    if localization is None:
        # The source language may live only in the key itself.
        return to_dotnet(key) if language == source_language else None
    plural = localization.get("variations", {}).get("plural")
    if plural:
        forms = {}
        for category, node in plural.items():
            value = unit_value(node)
            if value is not None:
                forms[category] = to_dotnet(value)
        return forms if "other" in forms else None
    if localization.get("substitutions"):
        raise SystemExit(f"{key!r}: strings with substitutions are not supported yet")
    value = unit_value(localization)
    if value is not None and language == "fr":
        # French uses the typographic apostrophe; a few Mac strings still have the straight one.
        value = value.replace("'", "\u2019")
        # and a no-break space before ":" (narrow before ; ! ?), which a few Mac strings miss.
        value = value.replace(" :", "\u00a0:").replace(" ;", "\u202f;").replace(" !", "\u202f!").replace(" ?", "\u202f?")
    return to_dotnet(value) if value is not None else None


def read_keys():
    keys = []
    for line in (ROOT / "tools" / "strings-keys.txt").read_text(encoding="utf-8").splitlines():
        line = line.rstrip("\n")
        if line.strip() and not line.startswith("#"):
            keys.append(line)
    return keys


def strings():
    catalog = json.loads((MAC / "Cumba" / "Resources" / "Localizable.xcstrings").read_text(encoding="utf-8"))
    source_language = catalog.get("sourceLanguage", "en")
    records = catalog["strings"]
    out, problems = {}, []
    for key in read_keys():
        record = records.get(key)
        if record is None:
            problems.append(f"not in the Mac catalog: {key!r}")
            continue
        out[key] = {}
        for language in LANGUAGES:
            value = entry_for(key, record, language, source_language)
            if value is None:
                problems.append(f"{key!r} has no {language}")
            else:
                out[key][language] = value
    windows = json.loads((ROOT / "tools" / "windows-strings.json").read_text(encoding="utf-8"))["strings"]
    for key, record in windows.items():
        if key in out:
            problems.append(f"{key!r} is both a Mac and a Windows string")
        missing = [lang for lang in LANGUAGES if lang not in record]
        if missing:
            problems.append(f"{key!r} has no {', '.join(missing)}")
        out[key] = {lang: to_dotnet(record[lang], placeholders=True) for lang in LANGUAGES if lang in record}
    if problems:
        raise SystemExit("\n".join(problems))
    return {"languages": LANGUAGES, "strings": dict(sorted(out.items()))}


def palms():
    result = {}
    for name, folder in (("leading", "PalmsLeading"), ("trailing", "PalmsTrailing")):
        svg = (MAC / "Cumba" / "Resources" / "Assets.xcassets" / f"{folder}.imageset" / f"palms-{name}.svg").read_text()
        box = re.search(r'viewBox="([^"]+)"', svg)
        paths = re.findall(r'<path[^>]*\sd="([^"]+)"', svg)
        if not box or len(paths) != 1:
            raise SystemExit(f"palms-{name}.svg: expected a viewBox and one path")
        result["viewBox"] = [float(v) for v in box.group(1).split()]
        result[name] = paths[0]
    return result


def write(path, text):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8")
    print("wrote", path.relative_to(ROOT))


def main():
    write(ASSETS / "Strings.json", json.dumps(strings(), ensure_ascii=False, indent=2) + "\n")
    write(ASSETS / "Scenery" / "palms.json", json.dumps(palms(), indent=2) + "\n")
    themes = (MAC / "Cumba" / "Resources" / "BuiltInThemes.json").read_bytes()
    json.loads(themes)
    (ASSETS / "BuiltInThemes.json").write_bytes(themes)
    print("wrote", (ASSETS / "BuiltInThemes.json").relative_to(ROOT))


if __name__ == "__main__":
    main()
