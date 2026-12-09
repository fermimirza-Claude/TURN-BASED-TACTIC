"""
TBT — generator aset prototipe low-poly (Tahap 17c).

Membuat 3 model "chunky cartoon" yang langsung cocok dengan sistem visual Unity (Tahap 17a/17b):
  1. SK_Soldier_Base   — tubuh dasar 10 kelas prajurit (Limb_* terpisah + Socket_*).
  2. WPN_AssaultRifle  — senapan, origin di pegangan (menempel di Socket_Weapon).
  3. SK_Crabman        — musuh dasar, pose siaga (capit terangkat, badan merunduk).

Cara pakai (tanpa membuka/mengubah file .blend lain):
    blender --background --factory-startup --python tbt_prototype_assets.py -- <folder_fbx> <file_blend>

Konvensi (sama dengan Docs/BlenderToUnity_Guide.md):
  - 1 BU = 1 m, Z atas, karakter menghadap -Y (Front view). Kaki di origin (z = 0).
  - Kiri karakter = +X Blender (menjadi -X di Unity setelah ekspor).
  - Warna lewat atlas palet 256x256: UV setiap balok dipadatkan ke tengah sel (kolom, baris 0).
    Kolom: 0 kulit, 1 kain kelas, 2 kain gelap, 3 armor, 4 logam, 5 strap/sepatu, 6 visor/emisif, 7 aksen, 8-15 abu.
    Baris kelas dipilih di Unity (PaletteMaterialCache) → satu model untuk semua kelas.
  - Satu material bernama "M_Palette" (di-remap ke M_Palette_Model di Unity).
  - Bevel modifier 1 segmen (diterapkan saat ekspor) → siluet kartun, tetap < 1k tris.
  - Ekspor FBX: Scale FBX Units, Forward -Z, Up Y, Apply Transform, tanpa leaf bones/animasi.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

CELL = 1.0 / 16.0

# Kolom palet (lihat docstring)
SKIN, CLOTH, CLOTH_DARK, ARMOR, METAL, STRAP, VISOR, ACCENT = 0, 1, 2, 3, 4, 5, 6, 7
GREY_DARK, GREY_MID = 9, 11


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
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0


def palette_material():
    mat = bpy.data.materials.get("M_Palette") or bpy.data.materials.new("M_Palette")
    mat.diffuse_color = (0.8, 0.8, 0.8, 1.0)
    return mat


def add_box(bm, uv_layer, size, center, column, rot_deg=(0.0, 0.0, 0.0)):
    """Balok berukuran size (x,y,z) di center, diputar rot_deg (derajat, XYZ), UV dipadatkan ke sel `column`."""
    created = bmesh.ops.create_cube(bm, size=1.0)
    verts = created["verts"]
    scale = Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    rotation = Euler([math.radians(a) for a in rot_deg], 'XYZ').to_matrix().to_4x4()
    matrix = Matrix.Translation(Vector(center)) @ rotation @ scale
    bmesh.ops.transform(bm, matrix=matrix, verts=verts)

    uv = ((column + 0.5) * CELL, 0.5 * CELL)  # tengah sel pada baris 0
    for face in {f for v in verts for f in v.link_faces}:
        for loop in face.loops:
            loop[uv_layer].uv = uv


def make_mesh(name, boxes, parent, collection, material, bevel=0.02):
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    for box in boxes:
        add_box(bm, uv_layer, *box)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    obj.parent = parent
    mesh.materials.append(material)
    for poly in mesh.polygons:
        poly.use_smooth = False  # flat shading: band toon lebih tegas

    if bevel > 0.0:
        modifier = obj.modifiers.new("Bevel", 'BEVEL')
        modifier.width = bevel
        modifier.segments = 1
        modifier.limit_method = 'ANGLE'
    return obj


def make_empty(name, location, parent, collection, size=0.12):
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_type = 'ARROWS'
    empty.empty_display_size = size
    empty.location = location
    empty.parent = parent
    collection.objects.link(empty)
    return empty


def new_root(name):
    collection = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(collection)
    root = bpy.data.objects.new(name, None)
    root.empty_display_type = 'PLAIN_AXES'
    root.empty_display_size = 0.3
    collection.objects.link(root)
    return root, collection


# ----------------------------------------------------------------------------
# 1. Prajurit dasar — proporsi mengikuti hitbox Unity (unit pivot = 1 m di atas kaki):
#    kaki 0-0.9, badan 0.9-1.5, kepala pusat 1.72, lengan x ±0.44.
# ----------------------------------------------------------------------------
def build_soldier(material):
    root, col = new_root("SK_Soldier_Base")

    make_mesh("Limb_Legs", [
        ((0.46, 0.28, 0.16), (0.0, 0.0, 0.86), CLOTH_DARK),          # pinggul
        ((0.19, 0.23, 0.62), (0.12, 0.0, 0.5), CLOTH_DARK),          # paha+betis kiri
        ((0.19, 0.23, 0.62), (-0.12, 0.0, 0.5), CLOTH_DARK),         # kanan
        ((0.21, 0.26, 0.08), (0.12, 0.0, 0.57), ARMOR),              # pelindung lutut
        ((0.21, 0.26, 0.08), (-0.12, 0.0, 0.57), ARMOR),
        ((0.22, 0.34, 0.16), (0.12, -0.04, 0.08), STRAP),            # sepatu bot
        ((0.22, 0.34, 0.16), (-0.12, -0.04, 0.08), STRAP),
    ], root, col, material)

    make_mesh("Limb_Torso", [
        ((0.6, 0.36, 0.58), (0.0, 0.0, 1.2), CLOTH),                 # badan
        ((0.5, 0.08, 0.36), (0.0, -0.2, 1.26), ARMOR),               # pelat dada
        ((0.62, 0.38, 0.08), (0.0, 0.0, 0.94), STRAP),               # sabuk
        ((0.12, 0.06, 0.1), (0.14, -0.21, 0.94), METAL),             # gesper/kantong
        ((0.18, 0.16, 0.08), (0.0, 0.0, 1.52), SKIN),                # leher
    ], root, col, material)

    make_mesh("Limb_Head", [
        ((0.4, 0.38, 0.38), (0.0, 0.0, 1.73), SKIN),                 # kepala kotak besar (gaya chibi ringan)
        ((0.3, 0.04, 0.08), (0.0, -0.2, 1.76), VISOR),               # visor/mata
        ((0.08, 0.06, 0.08), (0.0, -0.21, 1.66), SKIN),              # hidung
        ((0.42, 0.4, 0.06), (0.0, 0.0, 1.9), CLOTH_DARK),            # rambut/topi dasar tipis
    ], root, col, material)

    for side, name in ((1.0, "Limb_ArmL"), (-1.0, "Limb_ArmR")):
        x = 0.42 * side
        make_mesh(name, [
            ((0.24, 0.28, 0.16), (x, 0.0, 1.44), ARMOR),             # bantalan bahu
            ((0.17, 0.2, 0.36), (x, 0.0, 1.23), CLOTH),              # lengan atas
            ((0.16, 0.19, 0.3), (x, -0.02, 0.97), CLOTH_DARK),       # lengan bawah
            ((0.15, 0.17, 0.13), (x, -0.04, 0.78), SKIN),            # tangan
        ], root, col, material)

    # Socket (empty, rotasi 0 → sumbu lokal = sumbu karakter setelah ekspor).
    make_empty("Socket_Head", (0.0, 0.0, 1.93), root, col)           # di atas kepala (helm)
    make_empty("Socket_Back", (0.0, 0.2, 1.25), root, col)           # punggung (+Y Blender = belakang)
    make_empty("Socket_Weapon", (-0.42, -0.12, 0.84), root, col)     # depan tangan kanan
    make_empty("Socket_Legs", (0.0, 0.0, 0.86), root, col)           # pinggul
    return root


# ----------------------------------------------------------------------------
# 2. Senapan serbu — origin = pegangan, laras ke -Y (depan karakter).
# ----------------------------------------------------------------------------
def build_rifle(material):
    root, col = new_root("WPN_AssaultRifle")
    make_mesh("Rifle", [
        ((0.08, 0.42, 0.13), (0.0, -0.12, 0.07), METAL),             # receiver
        ((0.04, 0.34, 0.04), (0.0, -0.5, 0.09), GREY_DARK),          # laras
        ((0.07, 0.1, 0.07), (0.0, -0.66, 0.09), GREY_DARK),          # muzzle
        ((0.07, 0.24, 0.1), (0.0, 0.2, 0.05), CLOTH),                # popor (warna kelas)
        ((0.06, 0.08, 0.16), (0.0, 0.0, -0.05), GREY_DARK),          # pegangan (di origin)
        ((0.06, 0.09, 0.18), (0.0, -0.18, -0.06), GREY_MID, (-12.0, 0.0, 0.0)),  # magasin
        ((0.05, 0.12, 0.05), (0.0, -0.12, 0.16), VISOR),             # optik
        ((0.085, 0.18, 0.06), (0.0, -0.3, 0.02), ACCENT),            # handguard aksen
    ], root, col, material, bevel=0.01)
    return root


# ----------------------------------------------------------------------------
# 3. Crabman — pose siaga: badan merunduk, capit terangkat, 4 kaki terbuka.
# ----------------------------------------------------------------------------
def build_crabman(material):
    root, col = new_root("SK_Crabman")

    legs = [((0.46, 0.4, 0.2), (0.0, 0.0, 0.56), ARMOR)]             # pinggul
    for sx in (1.0, -1.0):
        for sy in (1.0, -1.0):
            center = Vector((0.3 * sx, 0.2 * sy, 0.32))
            rot = (-18.0 * sy, 22.0 * sx, 0.0)
            legs.append(((0.12, 0.12, 0.6), tuple(center), SKIN, rot))
            # Ujung kaki tepat di ujung bawah kaki yang diputar: center + R * (0, 0, -panjang/2).
            tip = center + Euler([math.radians(a) for a in rot], 'XYZ').to_matrix() @ Vector((0.0, 0.0, -0.3))
            legs.append(((0.15, 0.15, 0.1), (tip.x, tip.y, max(tip.z, 0.05)), GREY_DARK, rot))
    make_mesh("Limb_Legs", legs, root, col, material)

    make_mesh("Limb_Torso", [
        ((0.95, 0.72, 0.42), (0.0, 0.04, 0.9), ARMOR, (8.0, 0.0, 0.0)),   # karapas
        ((0.7, 0.5, 0.26), (0.0, -0.06, 0.7), SKIN),                     # perut
        ((0.12, 0.12, 0.16), (-0.22, 0.2, 1.16), ACCENT, (20.0, 0.0, 0.0)),  # duri punggung
        ((0.12, 0.12, 0.2), (0.0, 0.24, 1.18), ACCENT, (20.0, 0.0, 0.0)),
        ((0.12, 0.12, 0.16), (0.22, 0.2, 1.16), ACCENT, (20.0, 0.0, 0.0)),
    ], root, col, material, bevel=0.03)

    make_mesh("Limb_Head", [
        ((0.34, 0.3, 0.24), (0.0, -0.38, 1.0), SKIN),                    # kepala
        ((0.05, 0.05, 0.22), (0.09, -0.42, 1.2), SKIN, (-12.0, 8.0, 0.0)),   # tangkai mata
        ((0.05, 0.05, 0.22), (-0.09, -0.42, 1.2), SKIN, (-12.0, -8.0, 0.0)),
        ((0.1, 0.1, 0.1), (0.11, -0.45, 1.32), VISOR),                   # mata menyala
        ((0.1, 0.1, 0.1), (-0.11, -0.45, 1.32), VISOR),
        ((0.06, 0.1, 0.06), (0.07, -0.56, 0.92), GREY_DARK, (0.0, 0.0, 15.0)),  # mandibula
        ((0.06, 0.1, 0.06), (-0.07, -0.56, 0.92), GREY_DARK, (0.0, 0.0, -15.0)),
    ], root, col, material)

    for side, name in ((1.0, "Limb_ArmL"), (-1.0, "Limb_ArmR")):
        make_mesh(name, [
            ((0.16, 0.16, 0.42), (0.55 * side, -0.12, 1.0), SKIN, (25.0, -35.0 * side, 0.0)),   # lengan terangkat
            ((0.3, 0.36, 0.22), (0.72 * side, -0.36, 1.2), ARMOR, (15.0, 0.0, 10.0 * side)),     # capit besar
            ((0.12, 0.26, 0.1), (0.72 * side, -0.46, 1.05), ACCENT, (-20.0, 0.0, 0.0)),          # jepit bawah
        ], root, col, material, bevel=0.025)

    make_empty("Socket_Head", (0.0, -0.38, 1.14), root, col)
    make_empty("Socket_Back", (0.0, 0.3, 1.12), root, col)
    make_empty("Socket_Weapon", (-0.72, -0.5, 1.1), root, col)
    make_empty("Socket_Legs", (0.0, 0.0, 0.56), root, col)
    return root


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
        bake_space_transform=True,      # "Apply Transform": tanpa rotasi -90° X di Unity
        use_mesh_modifiers=True,        # bevel diterapkan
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

    report = []
    roots = [build_soldier(material), build_rifle(material), build_crabman(material)]
    bpy.context.view_layer.update()
    for root in roots:
        path = export_fbx(root, fbx_dir)
        report.append(f"{root.name}: {triangle_count(root)} tris -> {path}")

    # Tata letak hanya untuk file .blend sumber (setelah ekspor, supaya origin FBX tetap 0).
    roots[1].location = (1.2, 0.0, 1.0)
    roots[2].location = (-1.8, 0.0, 0.0)
    if blend_path:
        os.makedirs(os.path.dirname(blend_path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=blend_path)
        report.append("blend -> " + blend_path)

    print("[TBT] " + " | ".join(report))


main()
