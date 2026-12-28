# 2026-12-26 서 있을 때 뒷모습의 어깨·위팔이 부풀어 보임(블라인드 플레이 지적) → 삼각근·위팔 소매를 위팔뼈 축 쪽으로 줄인다
# 방법: 위팔뼈 축에서 잰 반지름 r 가운데 속 반지름 r0(갑옷 팔 굵기)를 넘는 부분만 K배로 누른다. r <= r0 인 정점(팔꿈치 갑옷 등)은 그대로.
#       어깨 윗선은 목 쪽에서 서서히, 겨드랑이 아래쪽은 팔 쪽에서 서서히 들어가게 해서 경계를 매끄럽게 한다.
#       위치만으로 정하는 연속 함수라 UV 때문에 갈라진 같은 자리 정점도 똑같이 움직인다. 정점 수·순서·UV·웨이트는 그대로, 셰이프 키에도 같은 변위.
# 사용: blender -b --factory-startup -P shoulder_slim_1226.py -- 입력.fbx 출력.fbx [K=0.25 R0=0.056 ...]
import bpy, sys, numpy as np
A = sys.argv[sys.argv.index("--") + 1:]; src, dst = A[:2]
P = dict(K=0.25,            # r0를 넘는 부분을 남기는 비율(작을수록 더 줄임)
         R0=0.056,          # 위팔 속 반지름(m)
         R0E=0.068,         # 팔꿈치 쪽 속 반지름(갑옷 팔 + 여유) — 소매 끝이 갑옷을 뚫지 않게
         T_IN=-0.45,        # 어깨 윗선이 줄기 시작하는 곳(위팔뼈 길이 비율, 음수 = 목 쪽)
         T_END0=1.08, T_END1=1.20)   # 소매 끝을 지나 효과가 사라지는 구간
for a in A[2:]:
    k, v = a.split("="); P[k] = float(v)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=src)
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE"); body = bpy.data.objects["ghost7_body"]; me = body.data; n = len(me.vertices)
def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
W = np.array(body.matrix_world); Wi = np.linalg.inv(W)
c = np.empty(n * 3); me.vertices.foreach_get("co", c); L0 = c.reshape(-1, 3); X = L0 @ W[:3, :3].T + W[:3, 3]
D = np.zeros((n, 3))
for s in ("Left", "Right"):
    p = np.array(arm.matrix_world @ arm.data.bones[s + "Arm"].head_local); q = np.array(arm.matrix_world @ arm.data.bones[s + "ForeArm"].head_local)
    d = q - p; L = np.linalg.norm(d); d /= L
    r = X - p; t = (r @ d) / L; perp = r - np.outer(r @ d, d); rad = np.linalg.norm(perp, axis=1); u = perp[:, 2] / np.maximum(rad, 1e-6)   # u: 위(+1)·아래(-1)
    r0 = P["R0"] + (P["R0E"] - P["R0"]) * ss(0.55, 0.9, t)
    top = ss(P["T_IN"], -0.03, t); bot = ss(-0.05, 0.20, t)                 # 윗면은 목 쪽부터, 옆·아랫면은 팔 쪽부터
    k = (bot + (top - bot) * ss(-0.2, 0.6, u)) * (1 - ss(P["T_END0"], P["T_END1"], t))
    rl = 0.115 + 0.055 * ss(0.15, 0.30, t); k *= 1 - ss(rl, rl + 0.04, rad)   # 축에서 먼 것(겨드랑이 아래 몸통 옆구리·자락)은 제외
    k = np.clip(k, 0, 1) * (rad > r0) * (t > P["T_IN"]) * (t < P["T_END1"])
    newr = r0 + (rad - r0) * P["K"]; move = (newr - rad) * k                # 음수 = 축 쪽으로
    D += perp / np.maximum(rad, 1e-6)[:, None] * move[:, None]
    m = np.abs(move) > 1e-5; print("SLIM", s, int(m.sum()), "max(mm)", round(float(-move.min()) * 1000, 1))
DL = D @ Wi[:3, :3].T
for kb in (me.shape_keys.key_blocks if me.shape_keys else []):
    c = np.empty(n * 3); kb.data.foreach_get("co", c); kb.data.foreach_set("co", (c.reshape(-1, 3) + DL).ravel())
me.vertices.foreach_set("co", (L0 + DL).ravel()); me.update()
print("KEYS", [k.name for k in me.shape_keys.key_blocks] if me.shape_keys else None, "PARAMS", P)
if arm.animation_data: arm.animation_data.action = None
bpy.ops.object.select_all(action='SELECT'); bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=dst, bake_anim=False, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
    axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False, use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
    add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False, armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
