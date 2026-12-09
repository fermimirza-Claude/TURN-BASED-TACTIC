"""
TBT — generator aset produksi low-poly (Tahap 17d, lanjutan tbt_prototype_assets.py).

Membuat semua aksesori & model yang sudah punya "slot" di Unity tapi masih primitive:
  - 10 helm kelas       HLM_<Kelas>     (menempel di Socket_Head prajurit)
  - 10 ransel kelas     BPK_<Kelas>     (Socket_Back)
  - 6 senjata           WPN_<Senjata>   (Socket_Weapon, origin = pegangan)
  - Auto-Turret         DEP_AutoTurret  (kaki di origin)
  - 5 mutasi alien      MUT_<Mutasi>    (socket Crabman)
  - 6 organ Ratu Induk  BOSS_<Organ>    (origin = pusat organ di BossDefinition)

Cara pakai (tanpa membuka/mengubah file .blend lain):
    blender --background --factory-startup --python tbt_production_assets.py -- <folder_fbx> <file_blend>

Konvensi sama dengan Docs/BlenderToUnity_Guide.md dan skrip prototipe:
  - 1 BU = 1 m, Z atas, depan karakter = -Y Blender (+Z Unity), kiri karakter = +X Blender (-X Unity).
  - Setiap primitive diberi UV ke tengah satu sel palet di baris 0 (kolom = slot warna). Baris kelas/alien
    dipilih di Unity (PaletteMaterialCache), jadi satu helm otomatis ikut warna kelas pemakainya.
  - Satu material "M_Palette". Bevel 1 segmen hanya pada sudut tajam (> 50 derajat), flat shading.

Koordinat socket (lihat build_soldier/build_crabman di tbt_prototype_assets.py):
  Prajurit: Socket_Head (0, 0, 1.93) = puncak kepala (kepala x +-0.2, y +-0.19, z 1.54..1.92)
            Socket_Back (0, 0.2, 1.25) = permukaan punggung (ransel ke +Y)
            Socket_Weapon (-0.42, -0.12, 0.84) = tangan kanan (laras ke -Y)
  Crabman:  Socket_Head (0, -0.38, 1.14), Socket_Back (0, 0.3, 1.12), Socket_Weapon (-0.72, -0.5, 1.1),
            Socket_Legs (0, 0, 0.56) (lantai = z -0.56 relatif socket)
  Boss (Unity → Blender: x_b = -x_u, y_b = -z_u, z_b = y_u). Pusat boss 1 m di atas lantai.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

CELL = 1.0 / 16.0
SKIN, CLOTH, CLOTH_DARK, ARMOR, METAL, STRAP, VISOR, ACCENT = 0, 1, 2, 3, 4, 5, 6, 7
GREY_BLACK, GREY_DARK, GREY_MID, GREY_LIGHT = 8, 9, 11, 13

BOX, CYL, SPH, CONE = "box", "cyl", "sph", "cone"


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    fbx_dir = argv[0] if len(argv) > 0 else os.path.join(os.path.dirname(bpy.data.filepath or "."), "fbx")
    blend_path = argv[1] if len(argv) > 1 else ""
    return fbx_dir, blend_path


def reset_scene():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for mesh in list(bpy.data.meshes):
        bpy.data.meshes.remove(mesh)
    for collection in list(bpy.data.collections):
        bpy.data.collections.remove(collection)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0


def palette_material():
    mat = bpy.data.materials.get("M_Palette") or bpy.data.materials.new("M_Palette")
    mat.diffuse_color = (0.8, 0.8, 0.8, 1.0)
    return mat


# ----------------------------------------------------------------------------
# Primitive: bentuk satuan (muat di kubus 1x1x1, pusat di origin) lalu diskalakan ke `size`,
# diputar `rot` (derajat XYZ) dan digeser ke `center`. Silinder/kerucut berporos Z.
# ----------------------------------------------------------------------------
def P(kind, size, center, column, rot=(0.0, 0.0, 0.0), segments=8):
    return (kind, size, center, column, rot, segments)


def B(size, center, column, rot=(0.0, 0.0, 0.0)):
    return P(BOX, size, center, column, rot)


def C(size, center, column, rot=(0.0, 0.0, 0.0), segments=8):
    return P(CYL, size, center, column, rot, segments)


def S(size, center, column, rot=(0.0, 0.0, 0.0), segments=8):
    return P(SPH, size, center, column, rot, segments)


def K(size, center, column, rot=(0.0, 0.0, 0.0), segments=6):
    return P(CONE, size, center, column, rot, segments)


def create_unit_shape(bm, kind, segments):
    if kind == BOX:
        return bmesh.ops.create_cube(bm, size=1.0)["verts"]
    if kind == SPH:
        try:
            return bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=max(4, segments - 2), radius=0.5)["verts"]
        except TypeError:  # Blender < 3.0
            return bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=max(4, segments - 2), diameter=0.5)["verts"]
    radius_top = 0.5 if kind == CYL else 0.0
    try:
        return bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                                     radius1=0.5, radius2=radius_top, depth=1.0)["verts"]
    except TypeError:
        return bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                                     diameter1=0.5, diameter2=radius_top, depth=1.0)["verts"]


def add_prim(bm, uv_layer, spec, mirror_x=False):
    kind, size, center, column, rot, segments = spec
    verts = create_unit_shape(bm, kind, segments)
    rx, ry, rz = rot
    cx, cy, cz = center
    if mirror_x:
        # Cermin bidang YZ: x → -x, rotasi Y & Z berbalik tanda.
        cx, ry, rz = -cx, -ry, -rz
    scale = Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    rotation = Euler([math.radians(rx), math.radians(ry), math.radians(rz)], 'XYZ').to_matrix().to_4x4()
    matrix = Matrix.Translation(Vector((cx, cy, cz))) @ rotation @ scale
    bmesh.ops.transform(bm, matrix=matrix, verts=verts)

    uv = ((column + 0.5) * CELL, 0.5 * CELL)
    for face in {f for v in verts for f in v.link_faces}:
        for loop in face.loops:
            loop[uv_layer].uv = uv


def make_mesh(name, prims, parent, collection, material, bevel=0.015, mirror_x=False):
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    for spec in prims:
        add_prim(bm, uv_layer, spec, mirror_x)
    if mirror_x:
        # Cermin membalik winding; kembalikan supaya normal tetap keluar.
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    obj.parent = parent
    mesh.materials.append(material)
    for poly in mesh.polygons:
        poly.use_smooth = False

    if bevel > 0.0:
        modifier = obj.modifiers.new("Bevel", 'BEVEL')
        modifier.width = bevel
        modifier.segments = 1
        modifier.limit_method = 'ANGLE'
        modifier.angle_limit = math.radians(50.0)  # hanya sudut balok; sisi silinder/bola tetap hemat
    return obj


def new_root(name):
    collection = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(collection)
    root = bpy.data.objects.new(name, None)
    root.empty_display_type = 'PLAIN_AXES'
    root.empty_display_size = 0.2
    collection.objects.link(root)
    return root, collection


def asset(name, prims, material, bevel=0.015, mirror_x=False):
    """Satu aset = root empty + satu mesh (1 draw call per aksesori)."""
    root, col = new_root(name)
    make_mesh(name + "_Mesh", prims, root, col, material, bevel, mirror_x)
    return root


# ----------------------------------------------------------------------------
# 1. Helm per kelas — origin = Socket_Head (puncak kepala). Kepala: x +-0.2, y +-0.19, z -0.39..-0.01.
# ----------------------------------------------------------------------------
def helmets():
    shell = lambda h=0.18, col=ARMOR, w=0.48, d=0.46: B((w, d, h), (0.0, 0.0, -0.02 - h * 0.25), col)
    return {
        # Vanguard: helm tempur standar, sisi telinga & visor strip.
        "HLM_Vanguard": [
            shell(),
            B((0.5, 0.38, 0.14), (0.0, 0.03, -0.15), ARMOR),
            B((0.4, 0.05, 0.07), (0.0, -0.225, -0.17), VISOR),
            B((0.08, 0.3, 0.05), (0.0, 0.0, 0.06), ACCENT),
        ],
        # Marksman: topi boonie bertepi lebar + monokular bidik di mata kanan.
        "HLM_Marksman": [
            B((0.44, 0.42, 0.1), (0.0, 0.0, -0.03), CLOTH_DARK),
            C((0.66, 0.64, 0.025), (0.0, 0.0, -0.08), CLOTH_DARK, segments=10),
            B((0.46, 0.44, 0.04), (0.0, 0.0, -0.06), CLOTH),
            C((0.07, 0.07, 0.12), (-0.09, -0.25, -0.18), METAL, (90.0, 0.0, 0.0)),
            C((0.06, 0.06, 0.02), (-0.09, -0.315, -0.18), VISOR, (90.0, 0.0, 0.0)),
        ],
        # Shadow Recon: tudung kain + kacamata malam 2 lensa + antena pendek.
        "HLM_ShadowRecon": [
            B((0.48, 0.44, 0.08), (0.0, 0.02, -0.01), CLOTH_DARK),
            B((0.06, 0.44, 0.36), (0.22, 0.02, -0.17), CLOTH_DARK),
            B((0.06, 0.44, 0.36), (-0.22, 0.02, -0.17), CLOTH_DARK),
            B((0.48, 0.08, 0.4), (0.0, 0.22, -0.18), CLOTH_DARK),
            B((0.36, 0.05, 0.06), (0.0, -0.215, -0.16), STRAP),
            C((0.09, 0.09, 0.08), (0.085, -0.25, -0.16), VISOR, (90.0, 0.0, 0.0)),
            C((0.09, 0.09, 0.08), (-0.085, -0.25, -0.16), VISOR, (90.0, 0.0, 0.0)),
            C((0.015, 0.015, 0.22), (-0.16, 0.12, 0.08), METAL, (0.0, 15.0, 0.0), segments=4),
        ],
        # Bastion: helm berat tertutup dengan jeruji pelindung wajah.
        "HLM_Bastion": [
            shell(0.22, ARMOR, 0.52, 0.5),
            B((0.08, 0.44, 0.3), (0.235, 0.02, -0.2), ARMOR),
            B((0.08, 0.44, 0.3), (-0.235, 0.02, -0.2), ARMOR),
            B((0.4, 0.04, 0.03), (0.0, -0.235, -0.14), METAL),
            B((0.4, 0.04, 0.03), (0.0, -0.235, -0.22), METAL),
            B((0.03, 0.04, 0.2), (0.0, -0.235, -0.2), METAL),
            B((0.12, 0.2, 0.04), (0.0, 0.05, 0.08), ACCENT),
        ],
        # Juggernaut: kubah tebal bergerigi, visor celah sempit.
        "HLM_Juggernaut": [
            B((0.56, 0.54, 0.26), (0.0, 0.0, -0.1), ARMOR),
            B((0.4, 0.4, 0.08), (0.0, 0.02, 0.06), ARMOR),
            B((0.36, 0.04, 0.04), (0.0, -0.275, -0.15), VISOR),
            B((0.56, 0.1, 0.14), (0.0, -0.24, -0.3), METAL),
            B((0.06, 0.36, 0.06), (0.0, 0.0, 0.12), ACCENT),
            B((0.1, 0.1, 0.06), (0.24, 0.0, -0.04), METAL),
            B((0.1, 0.1, 0.06), (-0.24, 0.0, -0.04), METAL),
        ],
        # Combat Engineer: helm proyek + lampu kepala.
        "HLM_CombatEngineer": [
            B((0.44, 0.44, 0.14), (0.0, 0.0, -0.04), ACCENT),
            B((0.56, 0.56, 0.03), (0.0, -0.02, -0.11), ACCENT),
            B((0.06, 0.4, 0.04), (0.0, 0.0, 0.04), CLOTH),
            C((0.1, 0.1, 0.06), (0.0, -0.245, -0.05), METAL, (90.0, 0.0, 0.0)),
            C((0.08, 0.08, 0.02), (0.0, -0.28, -0.05), VISOR, (90.0, 0.0, 0.0)),
        ],
        # Hazard Specialist: tudung armor + respirator dengan 2 tabung filter.
        "HLM_HazardSpecialist": [
            shell(0.16, ARMOR),
            B((0.5, 0.44, 0.24), (0.0, 0.03, -0.2), CLOTH_DARK),
            B((0.32, 0.05, 0.1), (0.0, -0.215, -0.15), VISOR),
            B((0.2, 0.1, 0.14), (0.0, -0.24, -0.3), METAL),
            C((0.1, 0.1, 0.1), (0.13, -0.27, -0.32), ACCENT, (90.0, 0.0, -30.0)),
            C((0.1, 0.1, 0.1), (-0.13, -0.27, -0.32), ACCENT, (90.0, 0.0, 30.0)),
        ],
        # Ordnance Expert: helm penjinak bom, visor besar.
        "HLM_OrdnanceExpert": [
            B((0.52, 0.5, 0.2), (0.0, 0.0, -0.06), ARMOR),
            B((0.5, 0.44, 0.24), (0.0, 0.04, -0.24), ARMOR),
            B((0.42, 0.05, 0.22), (0.0, -0.23, -0.2), VISOR),
            B((0.46, 0.06, 0.05), (0.0, -0.23, -0.07), METAL),
            B((0.08, 0.08, 0.08), (0.0, 0.0, 0.06), ACCENT),
        ],
        # Mind Controller: lingkar psionik + 3 kristal.
        "HLM_MindController": [
            B((0.46, 0.05, 0.06), (0.0, -0.215, -0.12), METAL),
            B((0.46, 0.05, 0.06), (0.0, 0.215, -0.12), METAL),
            B((0.05, 0.46, 0.06), (0.225, 0.0, -0.12), METAL),
            B((0.05, 0.46, 0.06), (-0.225, 0.0, -0.12), METAL),
            K((0.08, 0.08, 0.26), (0.0, -0.215, 0.0), VISOR, segments=4),
            K((0.06, 0.06, 0.18), (0.16, -0.16, -0.04), ACCENT, (0.0, 12.0, 0.0), segments=4),
            K((0.06, 0.06, 0.18), (-0.16, -0.16, -0.04), ACCENT, (0.0, -12.0, 0.0), segments=4),
            S((0.07, 0.07, 0.07), (0.0, -0.245, -0.12), VISOR, segments=6),
        ],
        # Shock Trooper: helm agresif dengan jambul + pelindung pipi.
        "HLM_ShockTrooper": [
            shell(0.16, ARMOR),
            B((0.08, 0.44, 0.12), (0.0, 0.02, 0.07), ACCENT),
            B((0.08, 0.16, 0.24), (0.23, -0.12, -0.2), ARMOR, (0.0, 0.0, -10.0)),
            B((0.08, 0.16, 0.24), (-0.23, -0.12, -0.2), ARMOR, (0.0, 0.0, 10.0)),
            B((0.36, 0.05, 0.06), (0.0, -0.22, -0.15), VISOR, (0.0, 0.0, 0.0)),
            B((0.16, 0.06, 0.06), (0.0, -0.215, -0.07), ACCENT),
        ],
    }


# ----------------------------------------------------------------------------
# 2. Ransel per kelas — origin = Socket_Back (permukaan punggung), isi ke +Y (belakang).
# ----------------------------------------------------------------------------
def backpacks():
    return {
        "BPK_Vanguard": [
            B((0.42, 0.18, 0.46), (0.0, 0.09, 0.0), STRAP),
            C((0.12, 0.12, 0.44), (0.0, 0.12, 0.29), CLOTH_DARK, (0.0, 90.0, 0.0)),
            B((0.3, 0.06, 0.16), (0.0, 0.2, -0.1), CLOTH),
        ],
        "BPK_Marksman": [
            B((0.38, 0.18, 0.44), (0.0, 0.09, 0.0), CLOTH_DARK),
            B((0.2, 0.08, 0.14), (0.0, 0.2, 0.08), METAL),
            C((0.02, 0.02, 0.5), (0.14, 0.14, 0.45), METAL, segments=4),
            S((0.05, 0.05, 0.05), (0.14, 0.14, 0.7), VISOR, segments=6),
        ],
        "BPK_ShadowRecon": [
            B((0.3, 0.12, 0.36), (0.0, 0.06, 0.02), CLOTH_DARK),
            C((0.08, 0.08, 0.3), (0.0, 0.1, -0.2), STRAP, (0.0, 90.0, 0.0)),
            B((0.06, 0.06, 0.12), (0.0, 0.13, 0.12), VISOR),
        ],
        "BPK_Bastion": [
            B((0.36, 0.12, 0.4), (0.0, 0.06, 0.0), METAL),
            B((0.56, 0.06, 0.7), (0.0, 0.16, -0.02), ARMOR),
            B((0.1, 0.07, 0.5), (0.0, 0.2, -0.02), ACCENT),
        ],
        "BPK_Juggernaut": [
            B((0.46, 0.22, 0.5), (0.0, 0.11, 0.0), METAL),
            C((0.3, 0.3, 0.2), (0.0, 0.26, -0.05), GREY_DARK, (0.0, 90.0, 0.0), segments=10),
            B((0.06, 0.1, 0.36), (-0.22, 0.04, -0.32), STRAP),
            B((0.48, 0.04, 0.06), (0.0, 0.23, 0.24), ACCENT),
        ],
        "BPK_CombatEngineer": [
            B((0.4, 0.18, 0.42), (0.0, 0.09, 0.0), STRAP),
            B((0.32, 0.12, 0.16), (0.0, 0.22, -0.08), ACCENT),
            B((0.04, 0.04, 0.34), (0.16, 0.2, 0.3), METAL, (0.0, -15.0, 0.0)),
            B((0.12, 0.04, 0.06), (0.2, 0.2, 0.46), METAL, (0.0, -15.0, 0.0)),
            C((0.1, 0.1, 0.1), (-0.14, 0.24, 0.12), METAL, (90.0, 0.0, 0.0)),
        ],
        "BPK_HazardSpecialist": [
            B((0.38, 0.08, 0.4), (0.0, 0.04, 0.0), STRAP),
            C((0.17, 0.17, 0.5), (0.1, 0.17, 0.0), METAL, segments=8),
            C((0.17, 0.17, 0.5), (-0.1, 0.17, 0.0), METAL, segments=8),
            C((0.12, 0.12, 0.06), (0.1, 0.17, 0.28), ACCENT),
            C((0.12, 0.12, 0.06), (-0.1, 0.17, 0.28), ACCENT),
            C((0.04, 0.04, 0.36), (0.24, 0.05, -0.18), CLOTH, (30.0, 0.0, 0.0), segments=4),
        ],
        "BPK_OrdnanceExpert": [
            B((0.4, 0.1, 0.48), (0.0, 0.05, 0.0), STRAP),
            C((0.1, 0.1, 0.5), (-0.13, 0.17, 0.05), CLOTH, segments=6),
            C((0.1, 0.1, 0.5), (0.0, 0.17, 0.05), CLOTH, segments=6),
            C((0.1, 0.1, 0.5), (0.13, 0.17, 0.05), CLOTH, segments=6),
            K((0.1, 0.1, 0.12), (-0.13, 0.17, 0.36), ACCENT, segments=6),
            K((0.1, 0.1, 0.12), (0.0, 0.17, 0.36), ACCENT, segments=6),
            K((0.1, 0.1, 0.12), (0.13, 0.17, 0.36), ACCENT, segments=6),
        ],
        "BPK_MindController": [
            B((0.34, 0.14, 0.42), (0.0, 0.07, 0.0), CLOTH_DARK),
            C((0.3, 0.3, 0.06), (0.0, 0.18, 0.08), METAL, (90.0, 0.0, 0.0), segments=10),
            C((0.18, 0.18, 0.07), (0.0, 0.2, 0.08), VISOR, (90.0, 0.0, 0.0), segments=10),
            K((0.06, 0.06, 0.3), (0.12, 0.1, 0.36), ACCENT, (0.0, 15.0, 0.0), segments=4),
            K((0.06, 0.06, 0.3), (-0.12, 0.1, 0.36), ACCENT, (0.0, -15.0, 0.0), segments=4),
        ],
        "BPK_ShockTrooper": [
            B((0.4, 0.16, 0.42), (0.0, 0.08, 0.02), ARMOR),
            C((0.14, 0.14, 0.34), (0.14, 0.2, -0.04), METAL),
            C((0.14, 0.14, 0.34), (-0.14, 0.2, -0.04), METAL),
            K((0.16, 0.16, 0.1), (0.14, 0.2, -0.26), GREY_DARK, (180.0, 0.0, 0.0)),
            K((0.16, 0.16, 0.1), (-0.14, 0.2, -0.26), GREY_DARK, (180.0, 0.0, 0.0)),
            B((0.06, 0.06, 0.12), (0.14, 0.2, -0.36), VISOR),
            B((0.06, 0.06, 0.12), (-0.14, 0.2, -0.36), VISOR),
            B((0.44, 0.04, 0.06), (0.0, 0.17, 0.2), ACCENT),
        ],
    }


# ----------------------------------------------------------------------------
# 3. Senjata — origin = pegangan, laras ke -Y. Popor CLOTH (warna kelas), logam METAL/GREY.
# ----------------------------------------------------------------------------
def weapons():
    return {
        "WPN_Carbine": [
            B((0.08, 0.34, 0.12), (0.0, -0.1, 0.07), METAL),
            C((0.035, 0.035, 0.26), (0.0, -0.4, 0.09), GREY_DARK, (90.0, 0.0, 0.0), segments=6),
            B((0.065, 0.18, 0.09), (0.0, 0.15, 0.05), CLOTH),
            B((0.06, 0.08, 0.15), (0.0, 0.0, -0.05), GREY_DARK),
            B((0.055, 0.08, 0.16), (0.0, -0.15, -0.05), GREY_MID, (-10.0, 0.0, 0.0)),
            B((0.045, 0.08, 0.05), (0.0, -0.1, 0.155), VISOR),
            B((0.08, 0.14, 0.05), (0.0, -0.28, 0.03), ACCENT),
        ],
        "WPN_PDW": [
            B((0.08, 0.28, 0.13), (0.0, -0.07, 0.07), METAL),
            C((0.035, 0.035, 0.1), (0.0, -0.26, 0.09), GREY_DARK, (90.0, 0.0, 0.0), segments=6),
            B((0.06, 0.08, 0.15), (0.0, 0.0, -0.05), GREY_DARK),
            B((0.05, 0.07, 0.22), (0.0, -0.12, -0.07), GREY_MID),
            B((0.03, 0.16, 0.03), (0.0, 0.14, 0.06), CLOTH),
            B((0.05, 0.03, 0.08), (0.0, 0.22, 0.04), CLOTH),
            B((0.04, 0.06, 0.04), (0.0, -0.08, 0.155), VISOR),
        ],
        "WPN_Pistol": [
            B((0.05, 0.2, 0.07), (0.0, -0.08, 0.06), METAL),
            B((0.055, 0.07, 0.15), (0.0, 0.0, -0.04), GREY_DARK, (-10.0, 0.0, 0.0)),
            C((0.02, 0.02, 0.04), (0.0, -0.19, 0.07), GREY_DARK, (90.0, 0.0, 0.0), segments=6),
            B((0.052, 0.04, 0.02), (0.0, -0.06, 0.1), ACCENT),
        ],
        "WPN_Shotgun": [
            B((0.09, 0.3, 0.12), (0.0, -0.08, 0.07), METAL),
            C((0.06, 0.06, 0.4), (0.0, -0.42, 0.1), GREY_DARK, (90.0, 0.0, 0.0), segments=8),
            C((0.05, 0.05, 0.32), (0.0, -0.38, 0.03), GREY_MID, (90.0, 0.0, 0.0), segments=6),
            B((0.08, 0.14, 0.07), (0.0, -0.34, 0.025), CLOTH),
            B((0.07, 0.26, 0.1), (0.0, 0.18, 0.04), CLOTH),
            B((0.06, 0.08, 0.15), (0.0, 0.0, -0.05), GREY_DARK),
        ],
        "WPN_SniperRifle": [
            B((0.08, 0.42, 0.12), (0.0, -0.12, 0.07), METAL),
            C((0.035, 0.035, 0.62), (0.0, -0.64, 0.09), GREY_DARK, (90.0, 0.0, 0.0), segments=6),
            C((0.06, 0.06, 0.08), (0.0, -0.97, 0.09), GREY_DARK, (90.0, 0.0, 0.0), segments=6),
            B((0.07, 0.3, 0.12), (0.0, 0.24, 0.04), CLOTH),
            B((0.06, 0.08, 0.15), (0.0, 0.0, -0.05), GREY_DARK),
            C((0.07, 0.07, 0.3), (0.0, -0.12, 0.19), GREY_DARK, (90.0, 0.0, 0.0), segments=8),
            C((0.06, 0.06, 0.02), (0.0, -0.275, 0.19), VISOR, (90.0, 0.0, 0.0), segments=8),
            B((0.02, 0.02, 0.18), (0.04, -0.55, 0.0), METAL, (0.0, -20.0, 0.0)),
            B((0.02, 0.02, 0.18), (-0.04, -0.55, 0.0), METAL, (0.0, 20.0, 0.0)),
        ],
        "WPN_HeavyCannon": [
            C((0.16, 0.16, 0.7), (0.0, -0.3, 0.1), METAL, (90.0, 0.0, 0.0), segments=8),
            C((0.2, 0.2, 0.08), (0.0, -0.66, 0.1), GREY_DARK, (90.0, 0.0, 0.0), segments=8),
            C((0.07, 0.07, 0.04), (0.0, -0.7, 0.1), VISOR, (90.0, 0.0, 0.0), segments=8),
            C((0.22, 0.22, 0.12), (0.0, 0.0, -0.06), GREY_DARK, (0.0, 90.0, 0.0), segments=10),
            B((0.06, 0.08, 0.14), (0.0, 0.0, -0.04), STRAP),
            B((0.08, 0.3, 0.06), (0.0, -0.2, 0.2), CLOTH),
            B((0.06, 0.06, 0.1), (0.0, -0.3, 0.25), ACCENT),
            B((0.18, 0.14, 0.04), (0.0, 0.08, 0.12), ARMOR),
        ],
    }


# ----------------------------------------------------------------------------
# 4. Auto-Turret — kaki di origin, tinggi ±1.1 m, laras ke -Y.
# ----------------------------------------------------------------------------
def turret():
    prims = [
        C((0.9, 0.9, 0.14), (0.0, 0.0, 0.07), GREY_DARK, segments=8),
        C((0.7, 0.7, 0.12), (0.0, 0.0, 0.2), METAL, segments=8),
        C((0.22, 0.22, 0.4), (0.0, 0.0, 0.46), GREY_MID, segments=8),
        B((0.6, 0.6, 0.38), (0.0, 0.02, 0.82), ARMOR),
        B((0.62, 0.3, 0.06), (0.0, -0.12, 1.02), CLOTH),
        B((0.3, 0.06, 0.1), (0.0, -0.32, 0.88), VISOR),
        C((0.07, 0.07, 0.6), (0.11, -0.52, 0.76), GREY_DARK, (90.0, 0.0, 0.0), segments=6),
        C((0.07, 0.07, 0.6), (-0.11, -0.52, 0.76), GREY_DARK, (90.0, 0.0, 0.0), segments=6),
        C((0.1, 0.1, 0.08), (0.11, -0.82, 0.76), METAL, (90.0, 0.0, 0.0), segments=6),
        C((0.1, 0.1, 0.08), (-0.11, -0.82, 0.76), METAL, (90.0, 0.0, 0.0), segments=6),
        B((0.2, 0.22, 0.22), (0.38, 0.06, 0.8), METAL),
        C((0.02, 0.02, 0.3), (-0.2, 0.2, 1.15), METAL, segments=4),
        S((0.06, 0.06, 0.06), (-0.2, 0.2, 1.3), ACCENT, segments=6),
    ]
    for angle in (0.0, 120.0, 240.0):
        rad = math.radians(angle)
        prims.append(B((0.12, 0.46, 0.08), (math.sin(rad) * 0.42, math.cos(rad) * 0.42, 0.05), STRAP, (0.0, 0.0, -angle)))
    return {"DEP_AutoTurret": prims}


# ----------------------------------------------------------------------------
# 5. Mutasi alien — origin = socket Crabman (lihat docstring).
# ----------------------------------------------------------------------------
def mutations():
    leap = []
    for side in (1.0, -1.0):
        x = 0.3 * side
        leap += [
            B((0.12, 0.14, 0.5), (x, 0.34, 0.14), SKIN, (-50.0, 0.0, 0.0)),       # paha naik ke belakang
            B((0.15, 0.17, 0.18), (x, 0.52, 0.32), ARMOR, (-50.0, 0.0, 0.0)),     # sendi lutut
            B((0.1, 0.1, 0.66), (x, 0.56, -0.1), SKIN, (18.0, 0.0, 0.0)),         # betis turun ke lantai
            B((0.16, 0.24, 0.06), (x, 0.48, -0.52), GREY_DARK),                   # telapak (lantai z -0.56)
        ]
    plating = []
    for side in (1.0, -1.0):
        x = 0.5 * side
        plating += [
            B((0.08, 0.7, 0.36), (x, 0.0, 0.32), ARMOR, (0.0, 12.0 * side, 0.0)),
            B((0.09, 0.5, 0.06), (x * 1.02, 0.0, 0.5), METAL, (0.0, 12.0 * side, 0.0)),
            S((0.06, 0.06, 0.06), (x * 1.08, -0.22, 0.3), METAL, segments=6),
            S((0.06, 0.06, 0.06), (x * 1.08, 0.22, 0.3), METAL, segments=6),
        ]
    plating += [B((0.7, 0.08, 0.3), (0.0, -0.36, 0.3), ARMOR, (-15.0, 0.0, 0.0))]
    return {
        "MUT_HeadCarapace": [
            B((0.44, 0.42, 0.1), (0.0, 0.0, -0.01), ARMOR),
            B((0.4, 0.1, 0.22), (0.0, -0.2, -0.1), ARMOR, (-20.0, 0.0, 0.0)),
            K((0.08, 0.08, 0.22), (0.12, 0.08, 0.12), ACCENT, (-25.0, 15.0, 0.0), segments=4),
            K((0.08, 0.08, 0.22), (-0.12, 0.08, 0.12), ACCENT, (-25.0, -15.0, 0.0), segments=4),
            K((0.1, 0.1, 0.28), (0.0, 0.12, 0.14), ACCENT, (-35.0, 0.0, 0.0), segments=4),
        ],
        "MUT_AcidSpitter": [
            S((0.34, 0.34, 0.3), (0.0, 0.04, 0.12), CLOTH, segments=8),
            S((0.18, 0.18, 0.16), (0.1, 0.0, 0.26), ACCENT, segments=6),
            C((0.1, 0.1, 0.5), (-0.12, -0.24, 0.2), SKIN, (-70.0, 0.0, 0.0), segments=6),
            K((0.16, 0.16, 0.12), (-0.12, -0.5, 0.29), CLOTH, (-70.0, 0.0, 0.0), segments=6),
            S((0.08, 0.08, 0.08), (-0.12, -0.56, 0.31), VISOR, segments=6),
        ],
        "MUT_LeapLegs": leap,
        "MUT_BlastPlating": plating,
        "MUT_FireGland": [
            S((0.24, 0.24, 0.2), (0.0, 0.08, 0.1), VISOR, segments=8),
            S((0.16, 0.16, 0.14), (0.08, 0.16, 0.2), ACCENT, segments=6),
            C((0.06, 0.06, 0.16), (0.0, -0.06, 0.16), GREY_DARK, (-60.0, 0.0, 0.0), segments=6),
            B((0.2, 0.04, 0.04), (0.0, 0.08, 0.2), ARMOR),
        ],
    }


# ----------------------------------------------------------------------------
# 6. Ratu Induk (boss 2x2) — satu FBX per organ, origin = BossLimbStats.localPosition.
#    Unity → Blender: x_b = -x_u, y_b = -z_u, z_b = y_u. Lantai di z_b = -1 - y_u(organ).
# ----------------------------------------------------------------------------
def boss():
    core_floor = -0.9  # organ inti di y_u = -0.1
    core = [
        B((2.6, 2.6, 0.9), (0.0, 0.1, -0.2), SKIN),                         # perut
        B((2.9, 2.7, 0.6), (0.0, 0.1, 0.35), ARMOR, (-4.0, 0.0, 0.0)),      # karapas bawah
        B((2.3, 2.2, 0.5), (0.0, 0.25, 0.75), ARMOR, (-6.0, 0.0, 0.0)),     # karapas atas
        B((1.4, 1.4, 0.3), (0.0, 0.4, 1.05), ARMOR, (-8.0, 0.0, 0.0)),
        B((2.95, 0.1, 0.08), (0.0, -0.7, 0.62), VISOR),                     # celah bercahaya
        B((2.4, 0.1, 0.08), (0.0, 0.4, 1.0), VISOR),
        B((1.6, 0.5, 0.6), (0.0, -1.35, 0.1), SKIN),                        # leher/rahang depan
        B((1.2, 0.3, 0.2), (0.0, -1.55, -0.12), GREY_DARK),                 # mulut
    ]
    for i, x in enumerate((-0.8, 0.0, 0.8)):                                # duri punggung
        core.append(K((0.3, 0.3, 0.7 if i == 1 else 0.5), (x, 0.7, 1.3), ACCENT, (25.0, 0.0, 0.0), segments=5))
    for side in (1.0, -1.0):                                                # 3 pasang kaki pendek ke lantai
        for y in (-0.4, 0.4, 1.1):
            core.append(B((0.26, 0.3, 0.9), (1.45 * side, y, core_floor + 0.45), SKIN, (0.0, -22.0 * side, 0.0)))
            core.append(B((0.34, 0.38, 0.12), (1.6 * side, y, core_floor + 0.06), GREY_DARK))
    crown = [
        S((0.9, 0.9, 0.5), (0.0, 0.0, -0.08), SKIN, segments=10),           # otak/kubah
        C((1.0, 1.0, 0.14), (0.0, 0.0, -0.26), ARMOR, segments=10),          # cincin dasar
    ]
    for i in range(6):
        angle = math.radians(i * 60.0 + 30.0)
        height = 0.55 if i in (2, 3) else 0.4                                # kristal depan lebih tinggi
        crown.append(K((0.16, 0.16, height), (math.sin(angle) * 0.42, -math.cos(angle) * 0.42, 0.05 + height * 0.35),
                       VISOR, (20.0 * math.cos(angle), 20.0 * math.sin(angle), 0.0), segments=4))  # condong keluar
    cannon = [
        C((0.5, 0.5, 0.5), (0.0, 0.35, 0.0), ARMOR, (90.0, 0.0, 0.0), segments=8),   # pangkal
        C((0.42, 0.42, 0.9), (0.0, -0.25, 0.0), CLOTH, (90.0, 0.0, 0.0), segments=8),  # tabung asam
        C((0.5, 0.5, 0.08), (0.0, -0.05, 0.0), ARMOR, (90.0, 0.0, 0.0), segments=8),  # rusuk
        C((0.5, 0.5, 0.08), (0.0, -0.35, 0.0), ARMOR, (90.0, 0.0, 0.0), segments=8),
        K((0.56, 0.56, 0.2), (0.0, -0.76, 0.0), ARMOR, (-90.0, 0.0, 0.0), segments=8),  # moncong melebar
        C((0.26, 0.26, 0.06), (0.0, -0.84, 0.0), VISOR, (90.0, 0.0, 0.0), segments=8),
        S((0.22, 0.22, 0.22), (0.0, 0.0, 0.25), ACCENT, segments=6),                    # kantung asam di atas
    ]
    # Cakar kiri boss: x_u = -1.85 → x_b = +1.85, y_u = -0.35 → lantai z_b = -0.65. Sisi luar = +X.
    claw = [
        B((0.45, 0.45, 0.5), (-0.15, 0.1, 0.25), ARMOR, (0.0, 20.0, 0.0)),            # bahu
        B((0.26, 0.28, 0.7), (0.05, 0.0, -0.05), SKIN, (0.0, -15.0, 0.0)),            # lengan
        B((0.4, 0.5, 0.3), (0.12, -0.18, -0.42), ARMOR),                              # tapak
        K((0.12, 0.12, 0.42), (0.2, -0.5, -0.45), ACCENT, (-85.0, 0.0, 0.0), segments=4),   # kuku depan
        K((0.12, 0.12, 0.36), (0.0, -0.46, -0.5), ACCENT, (-85.0, 0.0, 0.0), segments=4),
        K((0.12, 0.12, 0.5), (-0.05, -0.1, 0.62), ACCENT, (-20.0, -20.0, 0.0), segments=4),  # duri bahu
    ]
    sac = [
        S((0.9, 0.9, 0.85), (0.0, 0.0, -0.1), SKIN, segments=8),
        S((0.24, 0.24, 0.24), (0.3, -0.25, 0.1), VISOR, segments=6),
        S((0.22, 0.22, 0.22), (-0.28, -0.22, -0.05), VISOR, segments=6),
        S((0.2, 0.2, 0.2), (0.05, -0.38, -0.28), VISOR, segments=6),
        S((0.2, 0.2, 0.2), (0.3, 0.2, 0.25), VISOR, segments=6),
        B((0.06, 0.06, 0.8), (0.0, -0.44, -0.05), CLOTH, (0.0, 30.0, 0.0)),           # urat hijau
        B((0.06, 0.06, 0.7), (0.4, -0.1, 0.0), CLOTH, (0.0, -25.0, 0.0)),
        C((0.5, 0.5, 0.12), (0.0, 0.0, -0.59), GREY_DARK, segments=8),                # tangkai ke lantai
    ]
    return {"BOSS_Core": (core, False), "BOSS_Crown": (crown, False), "BOSS_Cannon": (cannon, False),
            "BOSS_ClawL": (claw, False), "BOSS_ClawR": (claw, True), "BOSS_Sac": (sac, False)}


# ----------------------------------------------------------------------------
# Ekspor
# ----------------------------------------------------------------------------
def select_hierarchy(root):
    bpy.ops.object.select_all(action='DESELECT')
    root.select_set(True)
    for child in root.children_recursive:
        child.select_set(True)
    bpy.context.view_layer.objects.active = root


def triangle_count(root):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    total = 0
    for obj in [root] + list(root.children_recursive):
        if obj.type != 'MESH':
            continue
        evaluated = obj.evaluated_get(depsgraph)
        mesh = evaluated.to_mesh()
        total += sum(len(p.vertices) - 2 for p in mesh.polygons)
        evaluated.to_mesh_clear()
    return total


def export_fbx(root, folder):
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, root.name + ".fbx")
    select_hierarchy(root)
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={'EMPTY', 'MESH'},
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='-Z',
        axis_up='Y',
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        add_leaf_bones=False,
        bake_anim=False,
        path_mode='AUTO',
    )
    return path


def main():
    fbx_dir, blend_path = parse_args()
    reset_scene()
    material = palette_material()

    roots = []
    for group in (helmets(), backpacks(), weapons(), turret(), mutations()):
        for name, prims in group.items():
            roots.append(asset(name, prims, material, bevel=0.01))
    for name, (prims, mirror) in boss().items():
        roots.append(asset(name, prims, material, bevel=0.03, mirror_x=mirror))

    bpy.context.view_layer.update()
    report = []
    for root in roots:
        export_fbx(root, fbx_dir)
        report.append(f"{root.name}={triangle_count(root)}")

    # Tata letak grid di file .blend sumber (setelah ekspor supaya origin FBX tetap 0).
    for i, root in enumerate(roots):
        root.location = ((i % 8) * 1.2, (i // 8) * 1.6, 0.0)
    if blend_path:
        os.makedirs(os.path.dirname(blend_path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    print(f"[TBT] {len(roots)} FBX -> {fbx_dir} | tris: " + ", ".join(report))


if __name__ == "__main__":
    main()
