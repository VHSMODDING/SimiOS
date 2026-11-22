#!/usr/bin/env python3
"""Copies the FreeSO official remesh pack (https://github.com/riperiperi/FSO.Remeshes) into the game's
Content/MeshReplace folder, as loose .fsom/.png files the engine already reads (RCMeshProvider).

- only remesh groups meant for Simitone (no "game": "freeso"/"none"), never Source/ nor alt_* variants;
- the pack's Simitone aliases (TSO file names -> TS1 ones, trees3 split) are applied;
- only meshes for objects SimiOS has (TS1 install + Content/TS1Extra), given as a list of file names;
- higher "priority" wins a file conflict;
- writes remesh_credits.json (creators and their groups that made it in) for the in-game credits.

usage: import-remeshes.py <FSO.Remeshes checkout> <names.txt> <out MeshReplace dir>
"""
import json, os, re, shutil, sys

repo, names_file, out = sys.argv[1:4]
root = os.path.join(repo, "remeshes")
have = {n.strip().lower() for n in open(names_file, encoding="latin-1") if n.strip()}
have_iff = {n[:-4].replace(".", "_") + "_iff" for n in have if n.endswith(".iff")}

def load(p):
    with open(p, encoding="utf-8-sig") as f:
        return json.loads(re.sub(r"^\s*//.*$", "", f.read(), flags=re.M))

alias = load(os.path.join(root, "metadata.json")).get("alias", {}).get("simitone", [])
FILE = re.compile(r"^(.+_iff)_(TEX_)?(\d+)\.(fsom|png)$", re.I)

def targets(base, is_tex, num, group_fsoms):
    """(target base, number) pairs a file goes to once the aliases are applied."""
    for a in alias:
        if a["from"].lower() != base.lower(): continue
        if "to" in a: return [(a["to"], num)]
        res = []
        for s in a["split"]:
            lo, n = s["dgrpFrom"], s["range"]
            if is_tex:
                if any(lo <= g < lo + n for g in group_fsoms): res.append((s["to"], num))
            elif lo <= num < lo + n:
                res.append((s["to"], num - lo + s["dgrpTo"]))
        return res
    return [(base, num)]

chosen = {}  # out name (lower) -> (priority, src, creator, group, out name)
groups = []
for creator in sorted(os.listdir(root)):
    cdir = os.path.join(root, creator)
    if not os.path.isdir(cdir): continue
    for group in sorted(os.listdir(cdir)):
        gdir = os.path.join(cdir, group)
        if not os.path.isdir(gdir) or not os.path.exists(os.path.join(gdir, "metadata.json")): continue
        meta = load(os.path.join(gdir, "metadata.json"))
        if meta.get("game", "") in ("freeso", "none"): continue
        files = [f for f in os.listdir(gdir) if FILE.match(f)]
        fsoms = [int(FILE.match(f).group(3)) for f in files if f.lower().endswith(".fsom")]
        out_files = {}  # target base -> [(out name, src)]
        aliased = False
        for f in files:
            m = FILE.match(f)
            base, tex, num, ext = m.group(1), m.group(2), int(m.group(3)), m.group(4).lower()
            for tbase, tnum in targets(base, bool(tex), num, fsoms):
                aliased |= tbase.lower() != base.lower()
                if tbase.lower() not in have_iff: continue
                out_files.setdefault(tbase.lower(), {})[f"{tbase.lower()}_{'TEX_' if tex else ''}{tnum}.{ext}".lower()] = \
                    (f"{tbase.lower()}_{'TEX_' if tex else ''}{tnum}.{ext}", os.path.join(gdir, f))
        groups.append((aliased, meta.get("priority", 0), creator, group, out_files))

#a group's meshes for one object go in together or not at all: a texture taken by another group (same file and
#number) would draw them with the wrong picture. Higher priority first, then the objects' own remeshes before aliased ones.
for aliased, prio, creator, group, out_files in sorted(groups, key=lambda g: (-g[1], g[0])):
    for tbase, files in out_files.items():
        clash = [n for n in files if n in chosen and n.split("_iff_")[1].startswith("tex_")]
        if clash:
            print(f"left out {creator}/{group} for {tbase}: texture {clash[0]} is {chosen[clash[0]][2]}/{chosen[clash[0]][3]}'s")
            continue
        for n, (name, src) in files.items():
            if n in chosen:
                print(f"kept {chosen[n][2]}/{chosen[n][3]}'s {name} over {creator}/{group}'s")
                continue
            chosen[n] = (prio, src, creator, group, name)

os.makedirs(out, exist_ok=True)
for prio, src, creator, group, name in chosen.values():
    shutil.copyfile(src, os.path.join(out, name))

credits = []
used = {}
for _, _, creator, group, _ in chosen.values():
    used.setdefault(creator, set()).add(group)
for creator in sorted(used, key=str.lower):
    cm = load(os.path.join(root, creator, "metadata.json")) if os.path.exists(os.path.join(root, creator, "metadata.json")) else {}
    groups = []
    for g in sorted(used[creator], key=str.lower):
        gm = load(os.path.join(root, creator, g, "metadata.json"))
        groups.append({k: v for k, v in {"name": gm.get("name", g), "url": gm.get("url", "")}.items() if v})
    credits.append({k: v for k, v in {"name": cm.get("name", creator), "url": cm.get("url", ""), "thread": cm.get("thread", ""), "groups": groups}.items() if v})
with open(os.path.join(out, "remesh_credits.json"), "w", encoding="utf-8") as f:
    json.dump({"source": "https://github.com/riperiperi/FSO.Remeshes", "forum": "https://forum.freeso.org/threads/fso-remeshes-official-repository.6775/",
               "creators": credits}, f, ensure_ascii=False, indent=1)
print(f"{len(chosen)} files, {len(credits)} creators, {sum(len(c['groups']) for c in credits)} groups")
