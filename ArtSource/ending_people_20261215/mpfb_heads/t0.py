import bpy, addon_utils, sys
r = addon_utils.enable("bl_ext.blender_org.mpfb", default_set=True, persistent=True)
print("ENABLED", r)
from bl_ext.blender_org.mpfb.services.humanservice import HumanService
from bl_ext.blender_org.mpfb.services.locationservice import LocationService
print("USERDATA", LocationService.get_user_data())
h = HumanService.create_human()
print("HUMAN", h.name, len(h.data.vertices), h.dimensions[:], [m.type for m in h.modifiers], len(h.data.shape_keys.key_blocks) if h.data.shape_keys else 0)
print("VG", [g.name for g in h.vertex_groups][:80])
