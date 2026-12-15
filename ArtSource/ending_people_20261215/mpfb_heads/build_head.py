# Step 1 (2026-12-15 MPFB head pass): build an MPFB (MakeHuman, CC0 assets) human per ending person, keep the head only.
# Output: mpfb_heads/<Name>_mpfb_full.blend (whole MPFB human + proxies, targets baked) for the next steps.
# usage: blender -b --factory-startup --python build_head.py -- [names...]
import bpy, addon_utils, sys, os, json
addon_utils.enable("bl_ext.blender_org.mpfb", default_set=True, persistent=True)
from bl_ext.blender_org.mpfb.services.humanservice import HumanService
from bl_ext.blender_org.mpfb.services.targetservice import TargetService
from bl_ext.blender_org.mpfb.services.locationservice import LocationService

HERE = os.path.dirname(os.path.abspath(__file__))
SYS = LocationService.get_mpfb_data("targets")
USR = LocationService.get_user_data()

# MakeHuman age macro: 0 = 1 y, 0.1875 = 11 y, 0.5 = 25 y, 1 = 90 y
def age(y):
    return 0.1875 + (y - 11) / 14 * 0.3125 if y < 25 else 0.5 + (y - 25) / 65 * 0.5

RACE = {"asian": 0.92, "caucasian": 0.08, "african": 0.0}
CFG = {
    # 50s Korean mother, tired
    "FamilyA": dict(macro=dict(gender=0.0, age=age(54), muscle=0.42, weight=0.58, proportions=0.5, height=0.35, cupsize=0.5, firmness=0.4),
                    skin="middleage_asian_female", hair="short01", brow="eyebrow010", lash="eyelashes02", eye="brown",
                    targets={"head/head-round": 0.35, "eyes/l-eye-bag-incr": 0.45, "eyes/r-eye-bag-incr": 0.45,
                             "mouth/mouth-angles-down": 0.35, "eyebrows/eyebrows-angle-up": 0.25, "cheek/l-cheek-volume-incr": 0.2,
                             "cheek/r-cheek-volume-incr": 0.2, "nose/nose-scale-horiz-incr": 0.15, "neck/neck-double-incr": 0.15}),
    # 20s Korean son
    "FamilyB": dict(macro=dict(gender=1.0, age=age(22), muscle=0.5, weight=0.45, proportions=0.6, height=0.6, cupsize=0.5, firmness=0.5),
                    skin="young_asian_male", hair="short02", brow="eyebrow008", lash="eyelashes01", eye="brown",
                    targets={"head/head-oval": 0.35, "chin/chin-width-decr": 0.2, "nose/nose-scale-vert-incr": 0.1,
                             "mouth/mouth-scale-horiz-decr": 0.1, "head/head-fat-decr": 0.2}),
    # 40s Korean lawyer, glasses
    "Lawyer": dict(macro=dict(gender=1.0, age=age(44), muscle=0.45, weight=0.55, proportions=0.55, height=0.55, cupsize=0.5, firmness=0.5),
                   skin="middleage_asian_male", hair="short04", brow="eyebrow004", lash="eyelashes01", eye="brown",
                   targets={"head/head-rectangular": 0.35, "nose/nose-scale-vert-incr": 0.2, "nose/nose-hump-incr": 0.15,
                            "mouth/mouth-angles-down": 0.15, "chin/chin-height-incr": 0.15, "cheek/l-cheek-inner-decr": 0.2,
                            "cheek/r-cheek-inner-decr": 0.2}),
    # 30s Korean paramedic
    "Paramedic": dict(macro=dict(gender=1.0, age=age(33), muscle=0.65, weight=0.5, proportions=0.55, height=0.55, cupsize=0.5, firmness=0.5),
                      skin="young_asian_male", hair="short01", brow="eyebrow009", lash="eyelashes01", eye="brown",
                      targets={"head/head-square": 0.4, "chin/chin-width-incr": 0.25, "chin/chin-prominent-incr": 0.15,
                               "nose/nose-width1-incr": 0.15, "mouth/mouth-scale-horiz-incr": 0.1, "eyebrows/eyebrows-trans-down": 0.15}),
}

# slightly more open eyes for everyone (the asian macro alone gives very narrow, dark slits at game distance)
EYE_OPEN = {"eyes/l-eye-height2-incr": 0.3, "eyes/r-eye-height2-incr": 0.3, "eyes/l-eye-scale-incr": 0.12, "eyes/r-eye-scale-incr": 0.12}

def asset(kind, name):
    return os.path.join(USR, kind, name, name + ".mhclo")

names = (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []) or list(CFG)
for n in names:
    c = CFG[n]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    md = dict(c["macro"]); md["race"] = dict(RACE)
    h = HumanService.create_human(mask_helpers=True, detailed_helpers=True, extra_vertex_groups=True, feet_on_ground=True, scale=0.1, macro_detail_dict=md)
    h.name = n + "_MPFB"
    tg = dict(EYE_OPEN); tg.update(c["targets"])
    for t, w in tg.items():
        TargetService.load_target(h, os.path.join(SYS, t + ".target.gz"), weight=w)
    bpy.context.view_layer.update()
    parts = {}
    for kind, nm in (("eyes", "high-poly"), ("eyebrows", c["brow"]), ("eyelashes", c["lash"]), ("hair", c["hair"])):
        bpy.ops.object.select_all(action="DESELECT")
        o = HumanService.add_mhclo_asset(asset(kind, nm), h, asset_type=kind.capitalize(), subdiv_levels=0, material_type="MAKESKIN")
        o.name = f"{n}_{kind}"
        parts[kind] = o.name
    # bake shape keys so the head mesh is plain geometry
    TargetService.bake_targets(h)
    info = {"skin": c["skin"], "eye": c["eye"], "parts": parts, "dims": list(h.dimensions)}
    h["ep_info"] = json.dumps(info)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, f"{n}_mpfb_full.blend"))
    print("[build]", n, info, {o.name: len(o.data.polygons) for o in bpy.data.objects if o.type == "MESH"})
