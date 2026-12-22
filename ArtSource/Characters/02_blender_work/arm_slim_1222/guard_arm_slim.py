# 2026-12-22 진압 경비(heavyguard_v2) 팔·어깨 부피 줄이기(직접 평가 2차 3-9절 "팔과 어깨가 풍선처럼 부풀어 보인다")
# 게임이 그리는 몸은 FBX가 아니라 메뉴 「Guard Pistol Assets」가 만든 Resources/GuardGear/SP_Hand_heavyguard_v2_body.asset 이다.
# 이 스크립트는 그 메시의 정점 '위치'만 고친다(정점 수·순서·법선·UV·웨이트·바인드 자세·손 블렌드셰이프·삼각형은 그대로).
# 입력은 항상 Tools/backup_look_1222/Guard/SP_Hand_heavyguard_v2_body.asset(고치기 전) → 다시 돌려도 같은 결과.
# 주의: 메뉴 「Guard Pistol Assets」를 다시 돌리면 메시가 FBX에서 새로 만들어져 이 수정이 사라진다. 그때는 백업을 새 메시로 바꾸고 이 스크립트를 다시 돌린다.
# 사용: blender -b --factory-startup --python guard_arm_slim.py -- [nowrite] [key=value ...]
import bpy, os, sys, re, json, math, struct, numpy as np
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/")
PROJ = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(HERE))))
SRC = PROJ + "/Tools/backup_look_1222/Guard/SP_Hand_heavyguard_v2_body.asset"
DST = PROJ + "/Assets/ShadowProtocol/Resources/GuardGear/SP_Hand_heavyguard_v2_body.asset"
FBX = PROJ + "/Tools/backup_look_1222/Guard/heavyguard_v2_final.fbx"
OUT = os.environ.get("LOOK_OUT", HERE + "/renders"); os.makedirs(OUT, exist_ok=True)
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
P = dict(upper=0.66, fore=0.76, cap=0.74,      # 반지름 곱: 위팔 / 아래팔(팔꿈치 쪽) / 어깨 끝(관절 안쪽 공 모양)
         wrist0=0.55, wrist1=0.92,             # 아래팔 길이의 이 구간에서 줄임이 0으로 풀린다(손목·장갑 이음 보존)
         sh_w=0.5)                             # 빗장뼈(Shoulder) 웨이트를 위팔 웨이트로 쳐 주는 비율
for a_ in ARGS:
    if "=" in a_: k_, v_ = a_.split("=", 1); P[k_] = float(v_)
LOG = {"params": P}

# ---------------------------------------------------------------- 메시 파일 읽기
txt = open(SRC, encoding="utf-8").read()
nv = int(re.search(r"m_VertexCount: (\d+)", txt).group(1))
m = re.search(r"_typelessdata: ([0-9a-f]+)", txt); raw = bytearray(bytes.fromhex(m.group(1)))
S0 = 40; off1 = (nv * S0 + 15) // 16 * 16; off2 = (off1 + nv * 8 + 15) // 16 * 16
assert off2 + nv * 32 == len(raw), (off2 + nv * 32, len(raw))
st0 = np.frombuffer(bytes(raw[:nv * S0]), np.float32).reshape(nv, 10).copy(); V = st0[:, :3].astype(np.float64)
st2 = np.frombuffer(bytes(raw[off2:off2 + nv * 32]), np.dtype([("w", "<f4", 4), ("i", "<u4", 4)])); BW = st2["w"].astype(np.float64); BI = st2["i"].astype(int)
ib = np.frombuffer(bytes.fromhex(re.search(r"m_IndexBuffer: ([0-9a-f]+)", txt).group(1)), np.uint16).astype(int).reshape(-1, 3)
bp = re.search(r"m_BindPose:\n(.*?)\n  m_BoneNameHashes", txt, re.S).group(1)
vals = [float(x) for x in re.findall(r"e\d\d: (\S+)", bp)]; BP = np.array(vals).reshape(-1, 4, 4); nb = len(BP)
BPOS = np.array([np.linalg.inv(b)[:3, 3] for b in BP])          # 뼈 자리(메시 좌표)
LOG["verts"] = nv; LOG["bones"] = nb

# ---------------------------------------------------------------- 뼈 이름: FBX의 뼈 자리와 맞춰 찾는다
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
FB = {b.name.split(":")[-1]: np.array(arm.matrix_world @ b.head_local) for b in arm.data.bones}
best = None
for sx in (1, -1):
    for sy in (1, -1):
        Q = BPOS * 100 * np.array([sx, sy, 1]); err = 0; mp = {}
        cnt_ = 0
        for n_, p_ in FB.items():
            d = np.linalg.norm(Q - p_, axis=1); j = int(d.argmin()); mp[n_] = j
            if "Hand" not in n_: err += d[j]; cnt_ += 1     # 손가락 뼈는 새 손에 맞춰 바인드 자리가 옮겨져 있어 뺀다
        if best is None or err / cnt_ < best[0]: best = (err / cnt_, sx, sy, mp)
err, sx, sy, BONE = best
LOG["bone_match"] = dict(mean_err_m=round(float(err), 5), sx=sx, sy=sy, n=len(FB))
assert err < 0.002, LOG
core = [s_ + b_ for s_ in ("Left", "Right") for b_ in ("Shoulder", "Arm", "ForeArm", "Hand")]
assert len({BONE[c] for c in core}) == 8, "팔 뼈 짝이 겹침"
SC = np.array([sx, sy, 1]) * 100.0          # 메시 좌표 → Blender 세계(m)
X = V * SC; BW_ = BPOS * SC
def bone(n): return BW_[BONE[n]]
def wof(names):
    idx = [BONE[n] for n in names if n in BONE]; w = np.zeros(nv)
    for k in range(4): w += np.where(np.isin(BI[:, k], idx), BW[:, k], 0)
    return w

# ---------------------------------------------------------------- 줄이기
Xn = X.copy(); ST = {}
for side in ("Left", "Right"):
    S, A, F, H = bone(side + "Shoulder"), bone(side + "Arm"), bone(side + "ForeArm"), bone(side + "Hand")
    wA = wof([side + "Arm"]) + P["sh_w"] * wof([side + "Shoulder"]); wF = wof([side + "ForeArm"])
    wS_only = wof([side + "Shoulder"])
    # 위팔
    ax = (F - A); la = np.linalg.norm(ax); ax /= la; rel = X - A; t = rel @ ax; rad = rel - np.outer(t, ax)
    r = np.linalg.norm(rad, axis=1)
    sel = wof([side + "Arm"]) > 0.6
    ST[side + "_upper_r_cm"] = [round(float(np.percentile(r[sel & (t > a * la) & (t <= b * la)], 90)) * 100, 1) for a, b in ((0, .25), (.25, .5), (.5, .75), (.75, 1))]
    inb = t < 0                               # 관절 안쪽: 공 모양으로(관절점 쪽으로)
    d_up = np.where(inb[:, None], rel * (P["cap"] - 1), rad * (P["upper"] - 1))
    # 빗장뼈 웨이트만 있는 몸통 쪽(목·가슴)은 관절에서 멀수록 덜
    near = np.clip(1 - (np.linalg.norm(rel, axis=1) - 0.10) / 0.08, 0, 1)
    wA_eff = (wof([side + "Arm"]) + P["sh_w"] * wS_only * near)
    Xn += d_up * wA_eff[:, None]
    # 아래팔
    ax2 = (H - F); lf = np.linalg.norm(ax2); ax2 /= lf; rel2 = X - F; t2 = rel2 @ ax2; rad2 = rel2 - np.outer(t2, ax2); r2 = np.linalg.norm(rad2, axis=1)
    sel2 = wF > 0.6
    ST[side + "_fore_r_cm"] = [round(float(np.percentile(r2[sel2 & (t2 > a * lf) & (t2 <= b * lf)], 90)) * 100, 1) for a, b in ((0, .25), (.25, .5), (.5, .75), (.75, 1))]
    u = np.clip((t2 / lf - P["wrist0"]) / (P["wrist1"] - P["wrist0"]), 0, 1); u = u * u * (3 - 2 * u)
    kf = P["fore"] + (1 - P["fore"]) * u
    Xn += rad2 * (kf - 1)[:, None] * wF[:, None]
    ST[side + "_len_cm"] = [round(la * 100, 1), round(lf * 100, 1)]
    mv = np.linalg.norm(Xn - X, axis=1)
    ST[side + "_hand_move_mm"] = round(float(mv[wof([n for n in BONE if n.startswith(side + "Hand")]) > 0.5].max()) * 1000, 2)
LOG["stats"] = ST
mv = np.linalg.norm(Xn - X, axis=1); LOG["moved"] = int((mv > 1e-4).sum()); LOG["max_move_cm"] = round(float(mv.max()) * 100, 2)
print("##LOG", json.dumps(LOG, ensure_ascii=False))

# ---------------------------------------------------------------- 사진(전·후, 진흙색)
def render(Xw, tag):
    bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
    me = bpy.data.meshes.new("g"); me.from_pydata([tuple(p) for p in Xw], [], [tuple(t) for t in ib if len(set(t)) == 3]); me.update()
    for p in me.polygons: p.use_smooth = True
    ob = bpy.data.objects.new("g", me); sc.collection.objects.link(ob)
    mat = bpy.data.materials.new("clay"); mat.use_nodes = True; b = mat.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = (0.6, 0.6, 0.62, 1); b.inputs["Roughness"].default_value = 0.5; me.materials.append(mat)
    sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x, sc.render.resolution_y = 900, 900; sc.view_settings.view_transform = 'Standard'
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.57, 0.6, 1)
    for n, rot, e in (("key", (50, 0, -35), 3.0), ("fill", (60, 0, 140), 1.2), ("rim", (70, 0, 200), 1.0)):
        l = bpy.data.lights.new(n, 'SUN'); l.energy = e; o = bpy.data.objects.new(n, l); sc.collection.objects.link(o); o.rotation_euler = [math.radians(a) for a in rot]
    cam = bpy.data.cameras.new("c"); cam.type = 'ORTHO'; co = bpy.data.objects.new("c", cam); sc.collection.objects.link(co); sc.camera = co
    for i, (az, el, tgt, scl) in enumerate(((0, 5, (0, 0, 1.25), 1.9), (180, 5, (0, 0, 1.25), 1.9), (60, 15, (0, 0, 1.3), 1.6), (90, 5, (0, 0, 1.3), 1.4))):
        a = math.radians(az); e = math.radians(el); d = Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))
        co.location = Vector(tgt) + d * 6; co.rotation_euler = (Vector(tgt) - co.location).to_track_quat('-Z', 'Y').to_euler(); cam.ortho_scale = scl
        sc.render.filepath = f"{OUT}/guard_{tag}_{i}.png"; bpy.ops.render.render(write_still=True)
if "norender" not in ARGS:
    render(X, "before"); render(Xn, os.environ.get("LOOK_TAG", "after"))

# ---------------------------------------------------------------- 쓰기
if "nowrite" not in ARGS:
    st0[:, :3] = (Xn / SC).astype(np.float32)
    raw[:nv * S0] = st0.tobytes()
    out = txt[:m.start(1)] + bytes(raw).hex() + txt[m.end(1):]
    open(DST, "w", encoding="utf-8", newline="\n").write(out)
    print("##WROTE", DST)
