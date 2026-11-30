#!/usr/bin/env python3
"""Diagnoses (and optionally fixes) 'UnityEngine.UI / EventSystems does not exist' compile errors.

Those errors mean the Unity UI package (com.unity.ugui) is not being loaded for this project; the checklist's C# is
not at fault. Run from the Unity project root (the folder with Assets/ and Packages/), editor closed:

    python3 tools/unity_doctor.py            # report only
    python3 tools/unity_doctor.py --fix      # add com.unity.ugui to Packages/manifest.json if it is missing
    python3 tools/unity_doctor.py --tests    # (with --fix) also add the Test Framework for the EditMode tests

Paste the report if the errors remain.
"""
import glob, json, os, re, sys

root = os.getcwd()
if not os.path.isdir(os.path.join(root, "Assets")):
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
if not os.path.isdir(os.path.join(root, "Assets")):
    sys.exit("Run this from the Unity project root (the folder containing Assets/ and Packages/).")

fix, tests = "--fix" in sys.argv, "--tests" in sys.argv

def read(path):
    try:
        with open(path, encoding="utf-8") as f:
            return f.read()
    except OSError:
        return None

# ---- editor version
ver_txt = read(os.path.join(root, "ProjectSettings", "ProjectVersion.txt")) or ""
m = re.search(r"m_EditorVersion:\s*([\d.]+\w*)", ver_txt)
version = m.group(1) if m else "unknown"
major = int(version.split(".")[0]) if version[:1].isdigit() else 0
print(f"Unity editor version : {version}")
ugui_for_editor = "2.0.0" if major >= 6000 or major == 2023 else "1.0.0"
tf_for_editor = "1.4.6" if major >= 6000 else "1.3.9"

# ---- manifest
mpath = os.path.join(root, "Packages", "manifest.json")
raw = read(mpath)
if raw is None:
    sys.exit("Packages/manifest.json not found.")
manifest = json.loads(raw)
deps = manifest.get("dependencies", {})
print(f"manifest dependencies: {len(deps)}")
print(f"  com.unity.ugui           : {deps.get('com.unity.ugui', 'MISSING')}")
print(f"  com.unity.modules.ui     : {deps.get('com.unity.modules.ui', 'MISSING')}")
print(f"  com.unity.modules.imgui  : {deps.get('com.unity.modules.imgui', 'MISSING')}")
print(f"  com.unity.test-framework : {deps.get('com.unity.test-framework', 'MISSING')}")

# ---- lock file and package cache
lock = read(os.path.join(root, "Packages", "packages-lock.json"))
if lock:
    entry = json.loads(lock).get("dependencies", {}).get("com.unity.ugui")
    print(f"packages-lock ugui   : {entry if entry else 'MISSING'}")
cache = glob.glob(os.path.join(root, "Library", "PackageCache", "com.unity.ugui*"))
print(f"Library/PackageCache : {[os.path.basename(c) for c in cache] or 'no com.unity.ugui folder'}")

# ---- stray assemblies that could shadow the UI assembly
clash = []
for asmdef in glob.glob(os.path.join(root, "Assets", "**", "*.asmdef"), recursive=True):
    try:
        name = json.loads(read(asmdef) or "{}").get("name", "")
    except ValueError:
        name = "(unreadable)"
    if name.startswith("UnityEngine.UI") or name.startswith("Unity.ugui"):
        clash.append((os.path.relpath(asmdef, root), name))
print(f"asmdefs named like the UI package inside Assets/: {clash or 'none'}")

# ---- verdict
print()
if "com.unity.ugui" not in deps:
    print("PROBLEM: com.unity.ugui is not in Packages/manifest.json, so UnityEngine.UI does not exist.")
    print(f"  fix: python3 tools/unity_doctor.py --fix   (adds com.unity.ugui {ugui_for_editor} for this editor)")
elif not cache:
    print("The manifest lists com.unity.ugui but it is not in Library/PackageCache: resolution failed or the cache is stale.")
    print("  fix: close Unity, delete Library/PackageCache and Packages/packages-lock.json, reopen (needs network if the")
    print("  package is not bundled with the editor), then check Window > Package Manager for error messages.")
elif clash:
    print("An asmdef inside Assets/ is named like the UI assembly and may shadow the real package. Remove or rename it.")
else:
    print("com.unity.ugui looks installed. Delete Library/ (editor closed) to force a clean reimport, and check")
    print("Window > Package Manager > In Project for a red error badge on Unity UI.")

if fix:
    added = []
    if "com.unity.ugui" not in deps:
        deps["com.unity.ugui"] = ugui_for_editor
        added.append(f"com.unity.ugui@{ugui_for_editor}")
    if tests and "com.unity.test-framework" not in deps:
        deps["com.unity.test-framework"] = tf_for_editor
        added.append(f"com.unity.test-framework@{tf_for_editor}")
    if added:
        with open(mpath + ".bak", "w", encoding="utf-8") as f:
            f.write(raw)
        manifest["dependencies"] = deps
        with open(mpath, "w", encoding="utf-8") as f:
            json.dump(manifest, f, indent=2)
            f.write("\n")
        print("\nadded:", ", ".join(added), "(original saved as Packages/manifest.json.bak)")
    else:
        print("\n--fix: nothing to add.")
