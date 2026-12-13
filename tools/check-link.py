#!/usr/bin/env python3
"""Check this integration's Astra Link declaration against the spec, before anyone else does.

    python tools/check-link.py [path to an AstraPlugins checkout]   (default: ../AstraPlugins, or ASTRA_PLUGINS)

What it checks, with the spec's own schemas and validator (AstraPlugins spec/games/schemas,
tools/schemalite.py):
  - astra-gi.toml passes manifest.schema.json (event words, tool names, the required result schema…);
  - every schema [integration.link] names exists and passes the restricted data-schema profile, and the
    context, every tool's result and every event's data the AI profile too, every trigger's data the
    trigger profile (link-v1.md section 6);
  - the skill file is within 16 KiB, and there are at most 16 tools (24 with a game tool);
  - the skill starts with its name/description frontmatter (without it Astra reads no Link table);
  - the creature kinds Threats.cs tells the AI are exactly the enum of
    astra/tools/threats_nearby.result.json, and the moons LethalWorld.cs names are get_status's
    (a name added in one place only would be bad_result).
Exit 0 when everything passes, 1 otherwise.
"""
import json
import os
import re
import sys
import tomllib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PLUGINS = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.environ.get("ASTRA_PLUGINS", os.path.join(ROOT, "..", "AstraPlugins")))
SCHEMAS = os.path.join(PLUGINS, "spec", "games", "schemas")
if not os.path.isfile(os.path.join(PLUGINS, "tools", "schemalite.py")):
    sys.exit(f"check-link: no AstraPlugins checkout at {PLUGINS} (give its path, or set ASTRA_PLUGINS)")
sys.path.insert(0, os.path.join(PLUGINS, "tools"))
import schemalite  # noqa: E402  (the spec's own validator)

failures = []


def check(ok, what):
    print(("PASS " if ok else "FAIL ") + what)
    if not ok:
        failures.append(what)


def valid(doc, schema):
    try:
        schemalite.validate(doc, schema)
        return True, ""
    except schemalite.SchemaError as e:
        return False, str(e)


def load_json(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


manifest_schema = load_json(os.path.join(SCHEMAS, "manifest.schema.json"))
data_profile = load_json(os.path.join(SCHEMAS, "link-v1-data-schema-profile.schema.json"))
ai_profile = load_json(os.path.join(SCHEMAS, "link-v1-ai-data-profile.schema.json"))
# A trigger's data names its properties as ids, each a {game_<key>} variable (link-v1.md section 6,
# "The trigger profile"); a spec from before it has no such file, and then the check is skipped.
trigger_path = os.path.join(SCHEMAS, "link-v1-trigger-data-profile.schema.json")
trigger_profile = load_json(trigger_path) if os.path.isfile(trigger_path) else None
# work_ended's data: a reason of the closed list and a progress count (link-v1.md section 6, "The
# work-ended profile"); a spec from before it has no such file, and then the check is skipped.
ended_path = os.path.join(SCHEMAS, "link-v1-work-ended-data-profile.schema.json")
ended_profile = load_json(ended_path) if os.path.isfile(ended_path) else None

with open(os.path.join(ROOT, "astra-gi.toml"), "rb") as f:
    manifest = tomllib.load(f)
ok, why = valid(manifest, manifest_schema)
check(ok, "astra-gi.toml passes manifest.schema.json" + (f": {why}" if why else ""))

link = manifest.get("integration", {}).get("link")
check(link is not None, "astra-gi.toml has [integration.link]")
link = link or {}

named = []  # (path, the stricter profile it must pass too or None, its name, what)
if "context" in link:
    named.append((link["context"], ai_profile, "the AI profile", "the context"))
for t in link.get("tools", []):
    named.append((t["params"], None, None, f"tool {t['name']}: params"))
    named.append((t["result"], ai_profile, "the AI profile", f"tool {t['name']}: result"))
for e in link.get("events", []):
    if "data" in e:
        named.append((e["data"], ai_profile, "the AI profile", f"event {e['name']}: data"))
        if e["name"] == "work_ended":
            named.append((e["data"], ended_profile, "the work-ended profile", f"event {e['name']}: data"))
for t in link.get("triggers", []):
    if "data" in t:
        named.append((t["data"], trigger_profile, "the trigger profile", f"trigger {t['name']}: data"))

for rel, stricter, stricter_name, what in named:
    if stricter_name == "the work-ended profile" and stricter is None:
        continue  # a stricter profile this spec does not have yet
    path = os.path.join(ROOT, rel)
    if not os.path.isfile(path):
        check(False, f"{what}: {rel} exists")
        continue
    doc = load_json(path)
    ok, why = valid(doc, data_profile)
    check(ok, f"{what}: {rel} passes the data-schema profile" + (f": {why}" if why else ""))
    if stricter is not None:
        ok, why = valid(doc, stricter)
        check(ok, f"{what}: {rel} passes {stricter_name}" + (f": {why}" if why else ""))

# The knowledge base (link-v1.md section 5, "Knowledge"; manifest.md section 2.6): Markdown files only,
# at most 256, each at most 256 KiB and 4 MiB in all, at most 4 folders deep, no link, a licence.
if "knowledge" in link:
    kroot = os.path.join(ROOT, link["knowledge"])
    check(os.path.isdir(kroot), f"the knowledge base {link['knowledge']} is a folder")
    check(bool(link.get("knowledge_licence")) and len(link.get("knowledge_licence", "")) <= 128,
          "the knowledge base declares its licence (knowledge_licence, at most 128 characters)")
    kfiles, ktotal, kbad = 0, 0, []
    for dirpath, dirnames, filenames in os.walk(kroot):
        depth = os.path.relpath(dirpath, kroot).count(os.sep) + (0 if dirpath == kroot else 1)
        if depth > 4:
            kbad.append(f"{os.path.relpath(dirpath, kroot)}: more than 4 folders deep")
        for d in dirnames:
            if os.path.islink(os.path.join(dirpath, d)):
                kbad.append(f"{d}: a link")
        for fn in filenames:
            fp = os.path.join(dirpath, fn)
            rel = os.path.relpath(fp, kroot)
            if os.path.islink(fp) or (hasattr(os.stat(fp), "st_nlink") and os.stat(fp).st_nlink > 1):
                kbad.append(f"{rel}: a link")
            if not fn.endswith(".md"):
                kbad.append(f"{rel}: not a .md file")
                continue
            size = os.path.getsize(fp)
            if size > 256 * 1024:
                kbad.append(f"{rel}: {size} bytes, over 256 KiB")
            try:
                open(fp, encoding="utf-8").read()
            except UnicodeDecodeError:
                kbad.append(f"{rel}: not UTF-8")
            kfiles += 1
            ktotal += size
    check(not kbad, "the knowledge base's files are Markdown, within their limits and no links" + (f": {'; '.join(kbad[:5])}" if kbad else ""))
    check(0 < kfiles <= 256 and ktotal <= 4 * 1024 * 1024,
          f"the knowledge base holds 1 to 256 files and at most 4 MiB ({kfiles} files, {ktotal} bytes)")

if "skill" in link:
    path = os.path.join(ROOT, link["skill"])
    check(os.path.isfile(path) and os.path.getsize(path) <= 16 * 1024, f"the skill {link['skill']} exists and is within 16 KiB")
# manifest.md section 2.6: 16 tools, 24 with a danger = "game" tool.
tool_cap = 24 if any(t.get("danger") == "game" for t in link.get("tools", [])) else 16
check(len(link.get("tools", [])) <= tool_cap, f"at most {tool_cap} tools")
for t in link.get("tools", []):
    # Astra prefixes "[From <name>, a game integration] " and caps the whole at 200 characters.
    room = 200 - len(f"[From {manifest['integration']['name']}, a game integration] ")
    check(len(t.get("description", "")) <= room, f"tool {t['name']}: its description fits beside Astra's prefix (<= {room} characters)")


# The skill's frontmatter: Astra drops the whole Link table of an integration whose skill has none
# (games/link/table.rs, skill_of), silently: the launcher and the catalogue accept the file as it is.
if "skill" in link:
    text = open(os.path.join(ROOT, link["skill"]), encoding="utf-8").read().replace("\r\n", "\n")
    m = re.match(r"---\n(.*?)\n---\n", text, re.S)
    fm = m.group(1) if m else ""
    check(bool(m) and re.search(r"^name: \S", fm, re.M) and re.search(r"^description: \S", fm, re.M),
          "the skill starts with a name/description frontmatter")


def cs_strings(path, pattern):
    body = open(os.path.join(ROOT, path), encoding="utf-8").read()
    m = re.search(pattern, body, re.S)
    return re.findall(r'"([a-z0-9_]+)"', m.group(1)) if m else None


def tuple_kinds():
    body = open(os.path.join(ROOT, "Threats.cs"), encoding="utf-8").read()
    m = re.search(r"Kinds =\s*\{(.*?)\};", body, re.S)
    return [k for _, k in re.findall(r'\("([a-z0-9_]+)", "([a-z0-9_]+)"\)', m.group(1))] if m else None


threats = load_json(os.path.join(ROOT, "astra", "tools", "threats_nearby.result.json"))["properties"]
kinds = tuple_kinds()
check(kinds is not None and kinds + ["other"] == threats["nearest"]["enum"], "Threats.Kinds (+ other) is threats_nearby's nearest enum")
moons = cs_strings("LethalWorld.cs", r"public static readonly string\[\] Moons =\s*\{(.*?)\};")
status = load_json(os.path.join(ROOT, "astra", "tools", "get_status.result.json"))["properties"]
check(moons is not None and moons + ["other", "unknown"] == status["moon"]["enum"], "LethalWorld.Moons (+ other, unknown) is get_status's moon enum")

goods = cs_strings("Store.cs", r"public static readonly string\[\] Words =\s*\{(.*?)\};")
buy = load_json(os.path.join(ROOT, "astra", "tools", "buy.json"))["properties"]
check(goods is not None and goods == buy["item"]["enum"], "Store.Words is buy's item enum")
bring = load_json(os.path.join(ROOT, "astra", "tools", "bring.json"))["properties"]
check(goods is not None and goods == bring["item"]["enum"], "Store.Words is bring's item enum")
store_src = open(os.path.join(ROOT, "Store.cs"), encoding="utf-8").read()
pairs = [w for _, w in re.findall(r'\("([a-z]+)", "([a-z_]+)"\)', store_src)]
check(pairs == goods, "Store.Goods names exactly Store.Words, in order")

ended = load_json(os.path.join(ROOT, "astra", "events", "work_ended.json"))["properties"]["reason"]["enum"]
for job in ("Carry.cs", "Guide.cs"):
    job_src = open(os.path.join(ROOT, job), encoding="utf-8").read()
    said = set(re.findall(r'(?:Abort|End)\("([a-z_]+)"', job_src))
    check(bool(said) and said <= set(ended), f"every reason {job} ends with is in work_ended's enum ({sorted(said)})")

# link-v1.md §5 "Actions in the game": a GI with a game tool declares a low stops tool.
tools_decl = link.get("tools", [])
if any(t.get("danger") == "game" for t in tools_decl):
    check(any(t.get("stops") is True for t in tools_decl), "a game tool is there, so is a stops = true tool (game-without-stop)")
check(all(t.get("danger") == "low" for t in tools_decl if t.get("stops") is True), "every stops tool is low (stops-not-low)")

# Every tool the table declares is one LethalLink.cs answers, and the other way round.
link_src = open(os.path.join(ROOT, "LethalLink.cs"), encoding="utf-8").read()
answered = re.findall(r'\.Tool\("([a-z_]+)"', link_src)
check(sorted(answered) == sorted(t["name"] for t in tools_decl), "LethalLink.cs answers exactly the tools astra-gi.toml declares")

print()
print("check-link: " + ("all passed" if not failures else f"{len(failures)} FAILED"))
sys.exit(1 if failures else 0)
