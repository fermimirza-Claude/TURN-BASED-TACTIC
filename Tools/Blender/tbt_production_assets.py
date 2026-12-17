"""
TBT — generator aset produksi low-poly v2 (Tahap 17d).

v2 = pass kualitas setelah review: v1 terlalu kotak/kaku. Perubahan gaya:
  - Balok dibulatkan per bagian (bevel 2 segmen, radius relatif ukuran bagian) → siluet "mainan" yang lembut.
  - Anggota badan memakai silinder meruncing (frustum), kepala & organ alien memakai bola/kubah.
  - Shading halus dengan tepi tajam otomatis (> 50 derajat), jadi band toon TBT/Toon tetap tegas di lipatan besar.
  - Detail sekunder: sol & ujung sepatu, sarung tangan, kantong, tali ransel, rel senjata, sendi kaki alien.
  - Model dasar prajurit, Crabman, dan senapan serbu ikut dibuat ulang (nama mesh Limb_* & Socket_* sama
    dengan prototipe 17c, jadi UnitVisualController tidak berubah).

Keluaran:
  <dir_model>/SK_Soldier_Base.fbx, SK_Crabman.fbx, WPN_AssaultRifle.fbx      (menimpa prototipe 17c)
  <dir_model>/Production/HLM_*, BPK_*, WPN_*, DEP_AutoTurret, MUT_*, BOSS_*  (38 FBX)

Cara pakai (tanpa membuka/mengubah file .blend lain):
    blender --background --factory-startup --python tbt_production_assets.py -- <dir_model> <file_blend>

Konvensi (Docs/BlenderToUnity_Guide.md): 1 BU = 1 m, Z atas, depan = -Y Blender (+Z Unity), kiri karakter =
+X Blender. Warna lewat atlas palet: UV setiap bagian di tengah satu sel baris 0, baris kelas dipilih di Unity.
Satu material "M_Palette". Ekspor FBX: Apply Transform, -Z forward, Y up, normal halus diekspor.

Koordinat socket:
  Prajurit: Socket_Head (0, 0, 1.93) puncak kepala | Socket_Back (0, 0.2, 1.25) punggung (+Y)
            Socket_Weapon (-0.16, -0.27, 1.1) tangan kanan (pose siap tempur), laras ke -Y | Socket_Legs (0, 0, 0.85)
  Crabman:  Socket_Head (0, -0.38, 1.14) | Socket_Back (0, 0.3, 1.12) | Socket_Weapon (-0.72, -0.5, 1.1)
            Socket_Legs (0, 0, 0.56) (lantai = z -0.56 relatif socket)
  Boss: organ di BossLimbStats.localPosition. Unity → Blender: x_b = -x_u, y_b = -z_u, z_b = y_u.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

CELL = 1.0 / 16.0
SKIN, CLOTH, CLOTH_DARK, ARMOR, METAL, STRAP, VISOR, ACCENT = 0, 1, 2, 3, 4, 5, 6, 7
G_BLACK, G_DARK, G_MID, G_LIGHT, G_WHITE = 8, 9, 11, 13, 15
# v3: kolom khusus permukaan (lihat peta permukaan PAL_Surface di Unity): 10 = cahaya kedua (emisi: lampu
# taktis warna kelas / racun hijau alien), 12 = logam senjata mengilap (metallic tinggi).
G_GLOW, G_GUN = 10, 12

BOX, CYL, SPH, DOME, CONE = "box", "cyl", "sph", "dome", "cone"
SHARP_ANGLE = math.radians(50.0)


# ----------------------------------------------------------------------------
# Primitive. Bentuk satuan (muat di kubus 1x1x1), diskalakan ke `size`, diputar `rot` (derajat XYZ), digeser ke `at`.
#   R(...)  balok membulat, round = fraksi sisi terpendek yang dibulatkan (0..0.5)
#   T(...)  silinder meruncing berporos Z, taper = jari-jari atas / jari-jari bawah (1 = silinder)
#   S(...)  bola, D(...) kubah (setengah bola atas, alas datar di z pusat), K(...) kerucut
# ----------------------------------------------------------------------------
def R(size, at, col, rot=(0, 0, 0), round=0.25):
    return (BOX, size, at, col, rot, 0, round)


def T(size, at, col, rot=(0, 0, 0), taper=1.0, seg=10):
    return (CYL, size, at, col, rot, seg, taper)


def S(size, at, col, rot=(0, 0, 0), seg=12):
    return (SPH, size, at, col, rot, seg, 0.0)


def D(size, at, col, rot=(0, 0, 0), seg=12):
    return (DOME, size, at, col, rot, seg, 0.0)


def K(size, at, col, rot=(0, 0, 0), seg=8):
    return (CONE, size, at, col, rot, seg, 0.0)


def limb(a, b, r0, r1, col, seg=10):
    """Silinder meruncing dari titik a (jari-jari r0) ke titik b (jari-jari r1) — untuk lengan, kaki, tangkai."""
    a, b = Vector(a), Vector(b)
    d = b - a
    rot = Vector((0, 0, 1)).rotation_difference(d.normalized()).to_euler('XYZ')
    mid = (a + b) * 0.5
    return (CYL, (r0 * 2, r0 * 2, d.length), tuple(mid), col, tuple(math.degrees(x) for x in rot), seg, r1 / r0)


def _build_prim(spec):
    kind, size, at, col, rot, seg, extra = spec
    bm = bmesh.new()
    if kind == BOX:
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
        offset = max(0.0, min(0.49, extra)) * min(size)
        if offset > 0.0005:
            bmesh.ops.bevel(bm, geom=list(bm.edges) + list(bm.verts), offset=offset, offset_type='OFFSET',
                            segments=2, profile=0.5, affect='EDGES', clamp_overlap=True)
    elif kind in (SPH, DOME):
        v_seg = max(4, (seg * 2 // 3) // 2 * 2)  # genap → ada cincin khatulistiwa untuk kubah
        bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=v_seg, radius=0.5)
        if kind == DOME:
            bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -1e-4], context='VERTS')
            bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=0)
        bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    else:
        top = 0.5 * extra if kind == CYL else 0.0
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=0.5, radius2=top, depth=1.0)
        bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    rotation = Euler([math.radians(a) for a in rot], 'XYZ').to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=Matrix.Translation(Vector(at)) @ rotation, verts=bm.verts)
    return bm, col


def build_mesh(name, prims, mirror_x=False):
    """Gabungkan primitive ke satu mesh (1 draw call), UV per bagian ke sel palet, normal halus + tepi tajam."""
    coords, faces, columns = [], [], []
    for spec in prims:
        bm, col = _build_prim(spec)
        base = len(coords)
        bm.verts.index_update()
        coords.extend(tuple(v.co) for v in bm.verts)
        for f in bm.faces:
            faces.append(tuple(base + v.index for v in f.verts))
            columns.append(col)
        bm.free()

    if mirror_x:
        coords = [(-x, y, z) for x, y, z in coords]
        faces = [tuple(reversed(f)) for f in faces]

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(coords, [], faces)
    uv = mesh.uv_layers.new(name="UVMap")
    for poly, col in zip(mesh.polygons, columns):
        for li in poly.loop_indices:
            uv.data[li].uv = ((col + 0.5) * CELL, 0.5 * CELL)
    for poly in mesh.polygons:
        poly.use_smooth = True
    mesh.set_sharp_from_angle(angle=SHARP_ANGLE)
    mesh.validate()
    return mesh


def mesh_object(name, prims, parent, collection, material, mirror_x=False):
    mesh = build_mesh(name, prims, mirror_x)
    mesh.materials.append(material)
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    obj.parent = parent
    return obj


def empty(name, location, parent, collection):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'ARROWS'
    e.empty_display_size = 0.12
    e.location = location
    e.parent = parent
    collection.objects.link(e)
    return e


def new_root(name):
    collection = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(collection)
    root = bpy.data.objects.new(name, None)
    root.empty_display_type = 'PLAIN_AXES'
    root.empty_display_size = 0.2
    collection.objects.link(root)
    return root, collection


def asset(name, prims, material, mirror_x=False):
    root, col = new_root(name)
    mesh_object(name + "_Mesh", prims, root, col, material, mirror_x)
    return root


def scaled(prims, k):
    """Skala seragam seluruh bagian terhadap origin (rotasi tetap) — dipakai untuk membesarkan senjata."""
    return [(kind, tuple(v * k for v in size), tuple(v * k for v in at), col, rot, seg, extra)
            for kind, size, at, col, rot, seg, extra in prims]


def sym(parts):
    """Gandakan bagian ke dua sisi: parts(side) dipanggil dengan side = +1 (kiri karakter) dan -1 (kanan)."""
    return parts(1.0) + parts(-1.0)


# ----------------------------------------------------------------------------
# 1. Prajurit dasar — POSE SIAP TEMPUR (v3): kaki terbuka (kiri maju), lutut menekuk, senjata dipegang dua tangan
#    di depan dada. Tinggi tetap sesuai hitbox Unity (kaki 0-0.9, badan 0.9-1.5, kepala pusat 1.72).
#    Socket_Weapon = pegangan tangan kanan; tangan kiri menopang di depan (area magasin/handguard).
# ----------------------------------------------------------------------------
WEAPON_GRIP = (-0.16, -0.27, 1.1)          # tangan kanan (origin senjata)
SUPPORT_HAND = (-0.08, -0.52, 1.08)        # tangan kiri menopang


def chitin(a, b, r, col, cover=0.4):
    """Pelat cangkang yang menutupi pangkal ruas a→b (lebih lebar dari ruasnya) — pengganti sendi bola polos."""
    a, b = Vector(a), Vector(b)
    tip = a + (b - a) * cover
    return [limb(tuple(a - (b - a).normalized() * r * 0.4), tuple(tip), r * 1.6, r * 0.95, col, seg=10)]


def build_soldier(material):
    root, col = new_root("SK_Soldier_Base")

    # Kaki: kiri (+X) maju, kanan mundur; lutut menekuk ke depan.
    legs = [R((0.44, 0.28, 0.2), (0.0, 0.0, 0.85), CLOTH_DARK, round=0.35)]
    for s, fwd in ((1.0, -0.14), (-1.0, 0.12)):
        hip = (0.12 * s, 0.0, 0.82)
        knee = (0.19 * s, fwd - 0.1, 0.48)
        ankle = (0.22 * s, fwd + 0.02, 0.14)
        legs += [
            limb(hip, knee, 0.11, 0.09, CLOTH_DARK),                                     # paha
            limb(knee, ankle, 0.088, 0.075, CLOTH_DARK),                                 # betis
            R((0.2, 0.1, 0.17), (knee[0], knee[1] - 0.08, knee[2] + 0.01), ARMOR, rot=(-15, 0, 0), round=0.4),  # pelindung lutut
            R((0.17, 0.18, 0.16), (ankle[0], ankle[1], 0.17), STRAP, round=0.3),         # leher sepatu
            R((0.19, 0.33, 0.1), (ankle[0], ankle[1] - 0.06, 0.07), STRAP, round=0.35),   # sepatu
            R((0.2, 0.34, 0.04), (ankle[0], ankle[1] - 0.06, 0.02), G_DARK, round=0.4),   # sol
            R((0.13, 0.13, 0.15), (0.2 * s, -0.04, 0.66), STRAP, round=0.3),             # kantong paha
        ]
    mesh_object("Limb_Legs", legs, root, col, material)

    torso = [
        R((0.58, 0.34, 0.3), (0.0, -0.01, 1.33), CLOTH, round=0.45),                 # dada lebar
        R((0.46, 0.28, 0.26), (0.0, 0.0, 1.08), CLOTH, round=0.45),                  # perut ramping
        R((0.48, 0.09, 0.3), (0.0, -0.16, 1.31), ARMOR, round=0.4),                  # rompi depan
        R((0.2, 0.03, 0.12), (0.0, -0.21, 1.36), G_DARK, round=0.35),                # pelat nama/panel
        R((0.06, 0.02, 0.04), (0.12, -0.215, 1.4), ACCENT, round=0.3),               # tanda kelas di dada
        R((0.5, 0.09, 0.34), (0.0, 0.16, 1.29), ARMOR, round=0.4),                   # rompi belakang
        R((0.07, 0.38, 0.05), (0.17, 0.0, 1.47), STRAP, round=0.4),                  # tali bahu
        R((0.07, 0.38, 0.05), (-0.17, 0.0, 1.47), STRAP, round=0.4),
        R((0.6, 0.36, 0.09), (0.0, 0.0, 0.95), STRAP, round=0.4),                    # sabuk
        R((0.09, 0.07, 0.07), (0.0, -0.19, 0.95), METAL, round=0.3),                 # gesper
        R((0.11, 0.08, 0.12), (0.17, -0.2, 1.04), STRAP, round=0.3),                 # kantong magasin
        R((0.11, 0.08, 0.12), (-0.17, -0.2, 1.04), STRAP, round=0.3),
        R((0.1, 0.1, 0.12), (0.27, 0.06, 1.0), STRAP, round=0.3),                    # kantong samping
        T((0.2, 0.2, 0.08), (0.0, 0.0, 1.5), SKIN, taper=0.95),                      # leher
        R((0.3, 0.26, 0.06), (0.0, 0.0, 1.46), CLOTH_DARK, round=0.4),               # kerah
    ]
    mesh_object("Limb_Torso", torso, root, col, material)

    head = [
        S((0.4, 0.38, 0.4), (0.0, 0.0, 1.73), SKIN, seg=14),                         # kepala bulat (muat di semua helm)
        R((0.07, 0.03, 0.08), (0.08, -0.18, 1.75), G_WHITE, round=0.45),             # mata (gaya kartun)
        R((0.07, 0.03, 0.08), (-0.08, -0.18, 1.75), G_WHITE, round=0.45),
        R((0.04, 0.02, 0.05), (0.08, -0.195, 1.745), G_BLACK, round=0.45),           # pupil
        R((0.04, 0.02, 0.05), (-0.08, -0.195, 1.745), G_BLACK, round=0.45),
        R((0.09, 0.03, 0.025), (0.08, -0.18, 1.805), CLOTH_DARK, rot=(0, 8, 0), round=0.4),   # alis (ekspresi fokus)
        R((0.09, 0.03, 0.025), (-0.08, -0.18, 1.805), CLOTH_DARK, rot=(0, -8, 0), round=0.4),
        R((0.06, 0.04, 0.06), (0.0, -0.19, 1.68), SKIN, round=0.45),                 # hidung
        R((0.09, 0.02, 0.02), (0.0, -0.162, 1.63), G_DARK, round=0.45),              # mulut
        R((0.05, 0.08, 0.1), (0.2, 0.0, 1.72), SKIN, round=0.45),                    # telinga
        R((0.05, 0.08, 0.1), (-0.2, 0.0, 1.72), SKIN, round=0.45),
        D((0.42, 0.4, 0.42), (0.0, 0.01, 1.73), CLOTH_DARK, rot=(-35, 0, 0), seg=14),  # rambut: kubah miring ke belakang
    ]
    mesh_object("Limb_Head", head, root, col, material)

    # Lengan: kanan memegang pegangan senjata, kiri menopang di depan. Bahu = pelat warna kelas (ACCENT).
    arms = {
        "Limb_ArmL": ((0.36, -0.02, 1.4), (0.36, -0.3, 1.12), SUPPORT_HAND, 1.0),
        "Limb_ArmR": ((-0.36, -0.02, 1.4), (-0.38, -0.12, 1.06), WEAPON_GRIP, -1.0),
    }
    for name, (shoulder, elbow, hand, side) in arms.items():
        hand_v, elbow_v = Vector(hand), Vector(elbow)
        wrist = tuple(hand_v + (elbow_v - hand_v).normalized() * 0.08)
        arm = [
            S((0.27, 0.3, 0.23), (shoulder[0] * 1.03, shoulder[1], shoulder[2] + 0.03), ACCENT, seg=12),  # bahu warna kelas
            R((0.08, 0.22, 0.06), (shoulder[0] * 1.08, shoulder[1], shoulder[2] + 0.12), ARMOR, round=0.4),  # strip bahu
            limb(shoulder, elbow, 0.08, 0.07, CLOTH),                                    # lengan atas
            R((0.15, 0.15, 0.13), elbow, ARMOR, round=0.4),                              # pelindung siku
            limb(elbow, wrist, 0.072, 0.064, CLOTH_DARK),                                # lengan bawah
            T((0.15, 0.15, 0.08), wrist, G_DARK, rot=tuple(math.degrees(a) for a in
              Vector((0, 0, 1)).rotation_difference((hand_v - elbow_v).normalized()).to_euler('XYZ')), seg=10),  # manset
            R((0.11, 0.13, 0.12), hand, G_DARK, round=0.4),                              # tangan bersarung
        ]
        mesh_object(name, arm, root, col, material)

    empty("Socket_Head", (0.0, 0.0, 1.93), root, col)
    empty("Socket_Back", (0.0, 0.2, 1.25), root, col)
    empty("Socket_Weapon", WEAPON_GRIP, root, col)
    empty("Socket_Legs", (0.0, 0.0, 0.85), root, col)
    return root


# ----------------------------------------------------------------------------
# 2. Crabman — karapas kubah, kaki beruas dengan pelat chitin di tiap sendi, ujung kaki = cakar kepiting yang
#    menapak (bukan jarum), capit besar dua jepit, kantung racun menyala di punggung.
# ----------------------------------------------------------------------------
def crab_foot(ankle, out_dir):
    """Cakar kepiting: telapak pipih + 2 jari runcing ke depan-luar menyentuh lantai (z = 0)."""
    ax, ay = ankle[0], ankle[1]
    ox, oy = out_dir
    yaw = math.degrees(math.atan2(ox, -oy))
    return [
        R((0.13, 0.17, 0.07), (ax, ay, 0.05), ARMOR, rot=(0, 0, yaw), round=0.4),
        K((0.06, 0.06, 0.16), (ax + ox * 0.08 + 0.03, ay + oy * 0.08, 0.03), G_DARK, rot=(90, 0, yaw + 20), seg=6),
        K((0.06, 0.06, 0.16), (ax + ox * 0.08 - 0.03, ay + oy * 0.08, 0.03), G_DARK, rot=(90, 0, yaw - 20), seg=6),
    ]


def build_crabman(material):
    root, col = new_root("SK_Crabman")

    legs = [S((0.5, 0.44, 0.26), (0.0, 0.0, 0.56), ARMOR, seg=10)]
    for sx in (1.0, -1.0):
        for sy in (1.0, -1.0):
            hip = (0.2 * sx, 0.16 * sy, 0.56)
            knee = (0.46 * sx, 0.3 * sy, 0.7)
            ankle = (0.56 * sx, 0.38 * sy, 0.1)
            legs += [limb(hip, knee, 0.09, 0.075, SKIN, seg=8)]
            legs += chitin(knee, ankle, 0.075, ARMOR)                                   # pelat lutut
            legs += chitin(hip, knee, 0.09, ARMOR, cover=0.3)                           # pelat pinggul
            legs += [limb(knee, ankle, 0.075, 0.05, SKIN, seg=8)]
            legs += crab_foot(ankle, (sx * 0.6, sy * 0.4))
    mesh_object("Limb_Legs", legs, root, col, material)

    torso = [
        D((1.0, 0.82, 0.62), (0.0, 0.05, 0.82), ARMOR, rot=(6, 0, 0), seg=14),     # karapas kubah
        S((0.78, 0.62, 0.36), (0.0, -0.02, 0.78), SKIN, seg=12),                    # perut
        D((0.6, 0.5, 0.3), (0.0, 0.12, 1.02), ARMOR, rot=(8, 0, 0), seg=12),        # lempeng atas
        D((0.92, 0.3, 0.26), (0.0, 0.3, 0.86), ARMOR, rot=(-25, 0, 0), seg=12),     # lempeng belakang (tumpuk)
        S((0.22, 0.2, 0.16), (0.0, 0.3, 1.1), G_GLOW, seg=10),                      # kantung racun menyala
        S((0.12, 0.12, 0.1), (0.12, 0.34, 1.06), G_GLOW, seg=8),
        K((0.1, 0.1, 0.22), (-0.22, 0.24, 1.12), ACCENT, rot=(-25, -10, 0), seg=6), # duri punggung
        K((0.12, 0.12, 0.26), (0.0, 0.16, 1.2), ACCENT, rot=(-25, 0, 0), seg=6),
        K((0.1, 0.1, 0.22), (0.22, 0.24, 1.12), ACCENT, rot=(-25, 10, 0), seg=6),
    ]
    mesh_object("Limb_Torso", torso, root, col, material)

    head = [
        S((0.36, 0.32, 0.26), (0.0, -0.38, 1.0), SKIN, seg=12),
        D((0.34, 0.26, 0.14), (0.0, -0.36, 1.06), ARMOR, rot=(-15, 0, 0), seg=12),  # pelat dahi chitin
        limb((0.08, -0.42, 1.08), (0.11, -0.45, 1.27), 0.025, 0.02, SKIN, seg=6),   # tangkai mata
        limb((-0.08, -0.42, 1.08), (-0.11, -0.45, 1.27), 0.025, 0.02, SKIN, seg=6),
        S((0.1, 0.1, 0.1), (0.11, -0.46, 1.3), VISOR, seg=8),                       # mata menyala
        S((0.1, 0.1, 0.1), (-0.11, -0.46, 1.3), VISOR, seg=8),
        K((0.06, 0.06, 0.16), (0.07, -0.55, 0.9), G_DARK, rot=(110, 0, 15), seg=6),  # mandibula
        K((0.06, 0.06, 0.16), (-0.07, -0.55, 0.9), G_DARK, rot=(110, 0, -15), seg=6),
        R((0.16, 0.04, 0.03), (0.0, -0.53, 0.98), G_BLACK, round=0.45),             # mulut
    ]
    mesh_object("Limb_Head", head, root, col, material)

    for side, name in ((1.0, "Limb_ArmL"), (-1.0, "Limb_ArmR")):
        shoulder = (0.38 * side, -0.12, 0.92)
        elbow = (0.62 * side, -0.2, 1.06)
        wrist = (0.72 * side, -0.42, 1.12)
        arm = [limb(shoulder, elbow, 0.08, 0.07, SKIN, seg=8)]
        arm += chitin(elbow, wrist, 0.07, ARMOR)                                        # pelat siku
        arm += chitin(shoulder, elbow, 0.08, ARMOR, cover=0.3)                          # pelat bahu
        arm += [
            limb(elbow, wrist, 0.07, 0.09, SKIN, seg=8),
            S((0.3, 0.34, 0.24), (0.72 * side, -0.48, 1.14), ARMOR, seg=10),                # pangkal capit
            K((0.16, 0.12, 0.34), (0.72 * side, -0.7, 1.2), ARMOR, rot=(-80, 0, 0), seg=8),   # jepit atas
            K((0.12, 0.1, 0.26), (0.72 * side, -0.66, 1.06), ACCENT, rot=(-100, 0, 0), seg=8),  # jepit bawah
            R((0.2, 0.05, 0.04), (0.72 * side, -0.52, 1.25), ACCENT, round=0.4),             # gerigi capit
        ]
        mesh_object(name, arm, root, col, material)

    empty("Socket_Head", (0.0, -0.38, 1.14), root, col)
    empty("Socket_Back", (0.0, 0.3, 1.12), root, col)
    empty("Socket_Weapon", (-0.72, -0.5, 1.1), root, col)
    empty("Socket_Legs", (0.0, 0.0, 0.56), root, col)
    return root


# ----------------------------------------------------------------------------
# 3. Helm per kelas — origin = Socket_Head (puncak kepala). Kepala: x +-0.19, y +-0.18, z -0.39..0.
#    Kubah (D) duduk di z -0.2 sehingga menutup separuh atas kepala; wajah tetap terlihat.
# ----------------------------------------------------------------------------
def helmets():
    def dome(col=ARMOR, w=0.47, d=0.45, h=0.5, z=-0.2):
        return D((w, d, h), (0.0, 0.0, z), col, seg=14)

    def rim(col=ARMOR, w=0.49, d=0.47, z=-0.2):
        return T((w, d, 0.05), (0.0, 0.0, z), col, seg=14)

    return {
        "HLM_Vanguard": [
            dome(), rim(), R((0.42, 0.05, 0.07), (0.0, -0.215, -0.17), VISOR, rot=(-10, 0, 0), round=0.45),
            R((0.07, 0.32, 0.05), (0.0, 0.0, 0.05), ACCENT, round=0.45),
            R((0.07, 0.1, 0.12), (0.23, 0.02, -0.2), METAL, round=0.4),
            R((0.07, 0.1, 0.12), (-0.23, 0.02, -0.2), METAL, round=0.4),
            T((0.05, 0.05, 0.08), (0.27, -0.03, -0.2), G_DARK, rot=(90, 0, 0), seg=8),       # lampu taktis
            T((0.04, 0.04, 0.012), (0.27, -0.075, -0.2), G_GLOW, rot=(90, 0, 0), seg=8),
            R((0.2, 0.06, 0.05), (0.13, -0.2, -0.08), ACCENT, rot=(-20, 0, 0), round=0.4),   # garis kelas
        ],
        "HLM_Marksman": [
            D((0.42, 0.4, 0.4), (0.0, 0.0, -0.16), CLOTH_DARK, seg=12),
            T((0.66, 0.64, 0.03), (0.0, 0.0, -0.16), CLOTH_DARK, seg=16),
            T((0.44, 0.42, 0.05), (0.0, 0.0, -0.13), CLOTH, seg=14),
            limb((-0.12, -0.16, -0.16), (-0.1, -0.3, -0.18), 0.04, 0.035, METAL, seg=8),
            T((0.06, 0.06, 0.02), (-0.1, -0.31, -0.18), VISOR, rot=(90, 0, 0), seg=8),
            R((0.04, 0.2, 0.03), (-0.2, -0.06, -0.17), METAL, round=0.4),
        ],
        "HLM_ShadowRecon": [
            D((0.5, 0.48, 0.5), (0.0, 0.03, -0.2), CLOTH_DARK, seg=14),
            R((0.5, 0.18, 0.38), (0.0, 0.15, -0.3), CLOTH_DARK, round=0.4),
            T((0.12, 0.12, 0.09), (0.085, -0.24, -0.17), G_DARK, rot=(90, 0, 0), taper=0.8, seg=10),
            T((0.12, 0.12, 0.09), (-0.085, -0.24, -0.17), G_DARK, rot=(90, 0, 0), taper=0.8, seg=10),
            T((0.08, 0.08, 0.02), (0.085, -0.29, -0.17), VISOR, rot=(90, 0, 0), seg=10),
            T((0.08, 0.08, 0.02), (-0.085, -0.29, -0.17), VISOR, rot=(90, 0, 0), seg=10),
            R((0.42, 0.06, 0.04), (0.0, -0.2, -0.12), STRAP, round=0.45),
            limb((-0.16, 0.1, -0.02), (-0.2, 0.16, 0.22), 0.012, 0.008, METAL, seg=5),
        ],
        "HLM_Bastion": [
            dome(ARMOR, 0.52, 0.5, 0.56), rim(ARMOR, 0.54, 0.52),
            R((0.1, 0.4, 0.3), (0.24, 0.02, -0.3), ARMOR, round=0.35),
            R((0.1, 0.4, 0.3), (-0.24, 0.02, -0.3), ARMOR, round=0.35),
            R((0.38, 0.04, 0.03), (0.0, -0.24, -0.25), METAL, round=0.45),
            R((0.38, 0.04, 0.03), (0.0, -0.24, -0.33), METAL, round=0.45),
            R((0.03, 0.04, 0.16), (0.0, -0.245, -0.3), METAL, round=0.45),
            R((0.1, 0.28, 0.07), (0.0, 0.02, 0.06), ACCENT, round=0.45),
            T((0.06, 0.06, 0.05), (0.31, -0.08, -0.25), G_GLOW, rot=(0, 90, 0), seg=8),     # lampu taktis
        ],
        "HLM_Juggernaut": [
            D((0.56, 0.54, 0.6), (0.0, 0.0, -0.22), ARMOR, seg=14),
            R((0.56, 0.5, 0.2), (0.0, 0.02, -0.3), ARMOR, round=0.3),
            R((0.34, 0.04, 0.035), (0.0, -0.265, -0.17), VISOR, round=0.45),
            R((0.5, 0.12, 0.14), (0.0, -0.22, -0.33), METAL, round=0.35),
            R((0.07, 0.4, 0.09), (0.0, 0.0, 0.07), ACCENT, round=0.45),
            S((0.08, 0.08, 0.08), (0.27, 0.0, -0.2), G_GLOW, seg=8),
            S((0.08, 0.08, 0.08), (-0.27, 0.0, -0.2), METAL, seg=8),
        ],
        "HLM_CombatEngineer": [
            D((0.46, 0.46, 0.46), (0.0, 0.0, -0.18), ACCENT, seg=14),
            T((0.58, 0.58, 0.03), (0.0, -0.03, -0.18), ACCENT, seg=16),
            R((0.07, 0.42, 0.07), (0.0, 0.0, 0.04), CLOTH, round=0.45),
            T((0.1, 0.1, 0.07), (0.0, -0.25, -0.1), METAL, rot=(80, 0, 0), taper=1.2, seg=10),
            T((0.08, 0.08, 0.02), (0.0, -0.29, -0.1), VISOR, rot=(80, 0, 0), seg=10),
            R((0.44, 0.03, 0.035), (0.0, -0.2, -0.14), STRAP, round=0.45),
        ],
        "HLM_HazardSpecialist": [
            D((0.48, 0.46, 0.46), (0.0, 0.0, -0.18), ARMOR, seg=14),
            R((0.48, 0.44, 0.24), (0.0, 0.04, -0.3), CLOTH_DARK, round=0.35),
            R((0.34, 0.05, 0.1), (0.0, -0.21, -0.16), VISOR, round=0.45),
            R((0.18, 0.1, 0.12), (0.0, -0.24, -0.3), METAL, round=0.45),
            T((0.1, 0.1, 0.1), (0.12, -0.26, -0.33), ACCENT, rot=(90, 0, -35), taper=1.1, seg=10),
            T((0.1, 0.1, 0.1), (-0.12, -0.26, -0.33), ACCENT, rot=(90, 0, 35), taper=1.1, seg=10),
            T((0.08, 0.08, 0.02), (0.15, -0.31, -0.33), G_DARK, rot=(90, 0, -35), seg=10),
            T((0.08, 0.08, 0.02), (-0.15, -0.31, -0.33), G_DARK, rot=(90, 0, 35), seg=10),
        ],
        "HLM_OrdnanceExpert": [
            D((0.54, 0.52, 0.56), (0.0, 0.02, -0.22), ARMOR, seg=14),
            R((0.52, 0.48, 0.24), (0.0, 0.05, -0.32), ARMOR, round=0.3),
            R((0.4, 0.06, 0.24), (0.0, -0.235, -0.24), VISOR, rot=(-6, 0, 0), round=0.3),
            R((0.44, 0.06, 0.05), (0.0, -0.24, -0.1), METAL, round=0.45),
            T((0.1, 0.1, 0.06), (0.0, 0.0, 0.06), ACCENT, seg=10),
        ],
        "HLM_MindController": [
            T((0.46, 0.44, 0.06), (0.0, 0.0, -0.13), METAL, seg=16),
            K((0.08, 0.08, 0.3), (0.0, -0.21, 0.02), VISOR, rot=(-12, 0, 0), seg=4),
            K((0.06, 0.06, 0.2), (0.15, -0.15, -0.02), ACCENT, rot=(-10, 18, 0), seg=4),
            K((0.06, 0.06, 0.2), (-0.15, -0.15, -0.02), ACCENT, rot=(-10, -18, 0), seg=4),
            K((0.05, 0.05, 0.16), (0.21, 0.06, -0.05), ACCENT, rot=(0, 22, 0), seg=4),
            K((0.05, 0.05, 0.16), (-0.21, 0.06, -0.05), ACCENT, rot=(0, -22, 0), seg=4),
            S((0.07, 0.05, 0.07), (0.0, -0.235, -0.13), VISOR, seg=8),
        ],
        "HLM_ShockTrooper": [
            dome(ARMOR, 0.48, 0.46, 0.48), rim(ARMOR, 0.5, 0.48),
            R((0.07, 0.46, 0.14), (0.0, 0.03, 0.08), ACCENT, round=0.4),
            R((0.07, 0.17, 0.22), (0.22, -0.12, -0.3), ARMOR, rot=(0, 0, -12), round=0.4),
            R((0.07, 0.17, 0.22), (-0.22, -0.12, -0.3), ARMOR, rot=(0, 0, 12), round=0.4),
            R((0.38, 0.05, 0.06), (0.0, -0.215, -0.17), VISOR, round=0.45),
            R((0.14, 0.05, 0.05), (0.0, -0.225, -0.09), ACCENT, round=0.45),
            T((0.05, 0.05, 0.05), (0.25, -0.08, -0.19), G_GLOW, rot=(0, 90, 0), seg=8),
        ],
    }


# ----------------------------------------------------------------------------
# 4. Ransel per kelas — origin = Socket_Back (permukaan punggung), isi ke +Y. Tali bahu ke depan.
# ----------------------------------------------------------------------------
def straps(z_top=0.24, z_bottom=-0.28):
    return sym(lambda s: [R((0.06, 0.06, z_top - z_bottom), (0.13 * s, -0.02, (z_top + z_bottom) * 0.5), STRAP, round=0.4)])


def backpacks():
    return {
        "BPK_Vanguard": straps() + [
            R((0.4, 0.2, 0.44), (0.0, 0.1, 0.0), STRAP, round=0.3),
            R((0.3, 0.08, 0.18), (0.0, 0.22, -0.08), CLOTH, round=0.35),
            T((0.12, 0.12, 0.44), (0.0, 0.12, 0.28), CLOTH_DARK, rot=(0, 90, 0), seg=10),
            R((0.42, 0.04, 0.04), (0.0, 0.21, 0.1), STRAP, round=0.45),
        ],
        "BPK_Marksman": straps() + [
            # Jubah bahu (mantel) + jubah punggung: siluet penembak jitu yang langsung dikenali.
            D((0.86, 0.56, 0.3), (0.0, -0.2, 0.1), CLOTH_DARK, rot=(-4, 0, 0), seg=16),
            S((0.36, 0.22, 0.2), (0.0, 0.0, 0.28), CLOTH_DARK, seg=12),                     # tudung terlipat
            R((0.5, 0.05, 0.7), (0.0, 0.21, -0.2), CLOTH_DARK, rot=(14, 0, 0), round=0.3),    # jubah punggung
            R((0.54, 0.06, 0.06), (0.0, 0.27, -0.55), CLOTH, rot=(14, 0, 0), round=0.4),      # tepi jubah
            K((0.12, 0.05, 0.16), (0.16, 0.28, -0.62), CLOTH_DARK, rot=(194, 0, 0), seg=4),    # sobekan
            K((0.12, 0.05, 0.16), (-0.14, 0.28, -0.61), CLOTH_DARK, rot=(194, 0, 0), seg=4),
            R((0.36, 0.18, 0.42), (0.0, 0.09, 0.0), CLOTH_DARK, round=0.3),
            R((0.22, 0.08, 0.16), (0.0, 0.21, 0.06), METAL, round=0.3),
            R((0.12, 0.02, 0.04), (0.0, 0.25, 0.08), VISOR, round=0.3),
            limb((0.13, 0.14, 0.2), (0.15, 0.16, 0.72), 0.012, 0.008, METAL, seg=5),
            S((0.05, 0.05, 0.05), (0.15, 0.16, 0.73), VISOR, seg=8),
        ],
        "BPK_ShadowRecon": straps(0.2, -0.22) + [
            R((0.28, 0.12, 0.34), (0.0, 0.06, 0.02), CLOTH_DARK, round=0.35),
            T((0.09, 0.09, 0.3), (0.0, 0.1, -0.2), STRAP, rot=(0, 90, 0), seg=10),
            R((0.05, 0.03, 0.1), (0.08, 0.135, 0.1), VISOR, round=0.4),
        ],
        "BPK_Bastion": straps() + [
            # Perisai menara di lengan bawah kiri (tangan penopang) — siluet tank.
            R((0.56, 0.08, 0.92), (0.38, -0.68, -0.22), ARMOR, rot=(0, 0, -18), round=0.2),
            R((0.6, 0.05, 0.06), (0.38, -0.73, 0.2), METAL, rot=(0, 0, -18), round=0.4),
            R((0.6, 0.05, 0.06), (0.38, -0.73, -0.64), METAL, rot=(0, 0, -18), round=0.4),
            R((0.1, 0.05, 0.7), (0.38, -0.73, -0.22), ACCENT, rot=(0, 0, -18), round=0.4),
            R((0.26, 0.05, 0.05), (0.38, -0.735, 0.06), G_GLOW, rot=(0, 0, -18), round=0.4),   # celah intip menyala
            R((0.06, 0.24, 0.12), (0.28, -0.5, -0.18), G_DARK, rot=(0, 0, -18), round=0.3),   # pegangan lengan
            R((0.34, 0.12, 0.38), (0.0, 0.06, 0.0), METAL, round=0.3),
            R((0.58, 0.07, 0.74), (0.0, 0.16, -0.02), ARMOR, round=0.2),
            R((0.1, 0.03, 0.56), (0.0, 0.205, -0.02), ACCENT, round=0.4),
            R((0.44, 0.03, 0.06), (0.0, 0.2, 0.22), METAL, round=0.4),
        ],
        "BPK_Juggernaut": straps() + [
            # Pauldron raksasa + pelat dada tebal: bahu jauh lebih lebar dari kelas lain.
            D((0.4, 0.46, 0.3), (0.45, -0.2, 0.18), ARMOR, rot=(0, 18, 0), seg=14),
            D((0.4, 0.46, 0.3), (-0.45, -0.2, 0.18), ARMOR, rot=(0, -18, 0), seg=14),
            T((0.42, 0.48, 0.05), (0.45, -0.2, 0.17), ACCENT, rot=(0, 18, 0), seg=14),
            T((0.42, 0.48, 0.05), (-0.45, -0.2, 0.17), ACCENT, rot=(0, -18, 0), seg=14),
            R((0.52, 0.08, 0.36), (0.0, -0.43, 0.04), ARMOR, round=0.3),                    # pelat dada
            R((0.3, 0.03, 0.06), (0.0, -0.475, 0.1), ACCENT, round=0.4),
            S((0.05, 0.03, 0.05), (0.17, -0.47, -0.08), METAL, seg=8),
            S((0.05, 0.03, 0.05), (-0.17, -0.47, -0.08), METAL, seg=8),
            R((0.44, 0.22, 0.48), (0.0, 0.11, 0.0), METAL, round=0.25),
            T((0.3, 0.3, 0.2), (0.0, 0.26, -0.04), G_DARK, rot=(0, 90, 0), seg=14),
            T((0.14, 0.14, 0.22), (0.0, 0.26, -0.04), METAL, rot=(0, 90, 0), seg=10),
            limb((-0.2, 0.08, -0.2), (-0.34, -0.06, -0.42), 0.03, 0.03, STRAP, seg=6),
            R((0.46, 0.04, 0.06), (0.0, 0.23, 0.22), ACCENT, round=0.4),
        ],
        "BPK_CombatEngineer": straps() + [
            # Ransel medis/perbaikan besar dengan palang dan lampu menyala.
            R((0.52, 0.3, 0.6), (0.0, 0.15, 0.02), STRAP, round=0.3),
            R((0.46, 0.06, 0.5), (0.0, 0.31, 0.02), ACCENT, round=0.3),
            R((0.1, 0.03, 0.3), (0.0, 0.345, 0.04), G_WHITE, round=0.3),                    # palang medis
            R((0.3, 0.03, 0.1), (0.0, 0.345, 0.04), G_WHITE, round=0.3),
            R((0.12, 0.2, 0.36), (0.31, 0.14, -0.04), STRAP, round=0.3),                    # kantong samping
            R((0.12, 0.2, 0.36), (-0.31, 0.14, -0.04), STRAP, round=0.3),
            T((0.12, 0.12, 0.08), (0.0, 0.18, 0.36), G_DARK, seg=10),                        # lampu suar
            S((0.1, 0.1, 0.1), (0.0, 0.18, 0.43), G_GLOW, seg=10),
            limb((0.14, 0.18, 0.14), (0.2, 0.2, 0.48), 0.025, 0.02, METAL, seg=6),
            R((0.12, 0.04, 0.07), (0.21, 0.2, 0.5), METAL, rot=(0, -15, 0), round=0.3),
            T((0.12, 0.12, 0.1), (-0.13, 0.22, 0.12), METAL, rot=(90, 0, 0), seg=10),
            T((0.06, 0.06, 0.02), (-0.13, 0.275, 0.12), VISOR, rot=(90, 0, 0), seg=10),
        ],
        "BPK_HazardSpecialist": straps() + [
            R((0.36, 0.08, 0.4), (0.0, 0.04, 0.0), STRAP, round=0.3),
            T((0.17, 0.17, 0.44), (0.1, 0.17, 0.0), METAL, seg=12),
            T((0.17, 0.17, 0.44), (-0.1, 0.17, 0.0), METAL, seg=12),
            D((0.17, 0.17, 0.12), (0.1, 0.17, 0.22), METAL, seg=12),
            D((0.17, 0.17, 0.12), (-0.1, 0.17, 0.22), METAL, seg=12),
            T((0.18, 0.18, 0.05), (0.1, 0.17, -0.08), ACCENT, seg=12),
            T((0.18, 0.18, 0.05), (-0.1, 0.17, -0.08), ACCENT, seg=12),
            limb((0.16, 0.12, -0.2), (0.3, -0.05, -0.36), 0.02, 0.02, CLOTH, seg=6),
        ],
        "BPK_OrdnanceExpert": straps() + [
            R((0.4, 0.1, 0.46), (0.0, 0.05, 0.0), STRAP, round=0.3),
            R((0.44, 0.06, 0.06), (0.0, 0.13, -0.12), METAL, round=0.4),
            R((0.44, 0.06, 0.06), (0.0, 0.13, 0.16), METAL, round=0.4),
        ] + [p for x in (-0.13, 0.0, 0.13) for p in (
            T((0.1, 0.1, 0.44), (x, 0.18, 0.04), CLOTH, seg=10),
            K((0.1, 0.1, 0.14), (x, 0.18, 0.33), ACCENT, seg=10),
            K((0.12, 0.12, 0.08), (x, 0.18, -0.2), G_DARK, rot=(180, 0, 0), seg=10))],
        "BPK_MindController": straps() + [
            R((0.32, 0.14, 0.4), (0.0, 0.07, 0.0), CLOTH_DARK, round=0.3),
            T((0.3, 0.3, 0.06), (0.0, 0.17, 0.08), METAL, rot=(90, 0, 0), seg=16),
            T((0.2, 0.2, 0.07), (0.0, 0.19, 0.08), VISOR, rot=(90, 0, 0), seg=16),
            S((0.09, 0.05, 0.09), (0.0, 0.23, 0.08), ACCENT, seg=10),
            K((0.06, 0.06, 0.32), (0.12, 0.1, 0.36), ACCENT, rot=(0, 15, 0), seg=4),
            K((0.06, 0.06, 0.32), (-0.12, 0.1, 0.36), ACCENT, rot=(0, -15, 0), seg=4),
        ],
        "BPK_ShockTrooper": straps() + [
            R((0.38, 0.16, 0.4), (0.0, 0.08, 0.02), ARMOR, round=0.3),
            T((0.14, 0.14, 0.3), (0.13, 0.2, -0.02), METAL, seg=12),
            T((0.14, 0.14, 0.3), (-0.13, 0.2, -0.02), METAL, seg=12),
            T((0.15, 0.15, 0.1), (0.13, 0.2, -0.22), G_DARK, taper=1.3, seg=12),
            T((0.15, 0.15, 0.1), (-0.13, 0.2, -0.22), G_DARK, taper=1.3, seg=12),
            K((0.12, 0.12, 0.16), (0.13, 0.2, -0.34), VISOR, rot=(180, 0, 0), seg=10),
            K((0.12, 0.12, 0.16), (-0.13, 0.2, -0.34), VISOR, rot=(180, 0, 0), seg=10),
            R((0.42, 0.04, 0.06), (0.0, 0.17, 0.2), ACCENT, round=0.4),
        ],
    }


# ----------------------------------------------------------------------------
# 5. Senjata — origin = pegangan, laras ke -Y. Popor CLOTH (warna kelas), logam METAL/G_*.
# ----------------------------------------------------------------------------
def grip(z=-0.06):
    return [R((0.05, 0.07, 0.15), (0.0, 0.01, z), G_DARK, rot=(12, 0, 0), round=0.35),
            R((0.04, 0.1, 0.02), (0.0, -0.04, -0.01), G_DARK, round=0.4)]  # pelindung pelatuk


def weapons():
    """v3: semua senjata dibesarkan 35% (terbaca jelas di layar HP), laras/receiver = logam senjata mengilap."""
    raw = {
        "WPN_AssaultRifle": grip() + [
            R((0.08, 0.4, 0.12), (0.0, -0.12, 0.07), G_GUN, round=0.25),
            R((0.07, 0.2, 0.09), (0.0, -0.4, 0.07), ACCENT, round=0.3),                    # handguard
            limb((0.0, -0.48, 0.09), (0.0, -0.66, 0.09), 0.02, 0.02, G_GUN, seg=8),        # laras
            T((0.05, 0.05, 0.07), (0.0, -0.67, 0.09), G_DARK, rot=(90, 0, 0), seg=8),
            R((0.07, 0.24, 0.1), (0.0, 0.2, 0.05), CLOTH, round=0.3),                       # popor
            R((0.05, 0.08, 0.18), (0.0, -0.18, -0.06), G_MID, rot=(-14, 0, 0), round=0.3),  # magasin
            R((0.03, 0.26, 0.02), (0.0, -0.14, 0.14), G_DARK, round=0.3),                  # rel
            R((0.045, 0.11, 0.05), (0.0, -0.12, 0.17), G_DARK, round=0.35),                # optik
            T((0.04, 0.04, 0.01), (0.0, -0.18, 0.17), VISOR, rot=(90, 0, 0), seg=8),
            R((0.045, 0.06, 0.12), (0.0, -0.44, -0.03), G_DARK, rot=(10, 0, 0), round=0.35),  # foregrip taktis
            T((0.045, 0.045, 0.1), (0.05, -0.42, 0.06), G_DARK, rot=(90, 0, 0), seg=8),     # senter taktis
            T((0.035, 0.035, 0.012), (0.05, -0.475, 0.06), G_GLOW, rot=(90, 0, 0), seg=8),
            T((0.06, 0.06, 0.1), (0.0, -0.7, 0.09), G_GUN, rot=(90, 0, 0), taper=0.85, seg=8),  # kompensator
        ],
        "WPN_Carbine": grip() + [
            R((0.08, 0.32, 0.12), (0.0, -0.1, 0.07), G_GUN, round=0.25),
            R((0.07, 0.14, 0.09), (0.0, -0.32, 0.07), CLOTH_DARK, round=0.3),
            limb((0.0, -0.38, 0.09), (0.0, -0.52, 0.09), 0.018, 0.018, G_GUN, seg=8),
            R((0.035, 0.12, 0.09), (0.0, 0.14, 0.06), CLOTH, round=0.4),
            R((0.06, 0.04, 0.12), (0.0, 0.21, 0.04), CLOTH, round=0.4),
            R((0.05, 0.08, 0.15), (0.0, -0.15, -0.05), G_MID, rot=(-10, 0, 0), round=0.3),
            R((0.04, 0.07, 0.05), (0.0, -0.08, 0.155), VISOR, round=0.4),
        ],
        "WPN_PDW": grip() + [
            R((0.08, 0.26, 0.13), (0.0, -0.06, 0.07), G_GUN, round=0.3),
            limb((0.0, -0.19, 0.09), (0.0, -0.28, 0.09), 0.022, 0.022, G_GUN, seg=8),
            R((0.05, 0.07, 0.22), (0.0, -0.11, -0.08), G_MID, round=0.3),
            R((0.03, 0.18, 0.03), (0.0, 0.14, 0.07), CLOTH, round=0.4),
            R((0.05, 0.03, 0.09), (0.0, 0.23, 0.05), CLOTH, round=0.4),
            R((0.04, 0.06, 0.04), (0.0, -0.06, 0.155), VISOR, round=0.4),
            R((0.085, 0.1, 0.03), (0.0, -0.14, 0.14), ACCENT, round=0.3),
        ],
        "WPN_Pistol": [
            R((0.05, 0.2, 0.07), (0.0, -0.07, 0.06), G_GUN, round=0.3),
            R((0.05, 0.07, 0.14), (0.0, 0.0, -0.03), G_DARK, rot=(-12, 0, 0), round=0.35),
            R((0.03, 0.07, 0.02), (0.0, -0.06, 0.0), G_DARK, round=0.4),
            T((0.03, 0.03, 0.03), (0.0, -0.18, 0.07), G_BLACK, rot=(90, 0, 0), seg=8),
            R((0.052, 0.04, 0.02), (0.0, -0.05, 0.1), ACCENT, round=0.4),
        ],
        "WPN_Shotgun": grip() + [
            R((0.09, 0.28, 0.12), (0.0, -0.08, 0.07), G_GUN, round=0.25),
            limb((0.0, -0.22, 0.1), (0.0, -0.62, 0.1), 0.03, 0.03, G_GUN, seg=10),
            limb((0.0, -0.22, 0.04), (0.0, -0.56, 0.04), 0.025, 0.025, G_MID, seg=8),
            R((0.08, 0.14, 0.07), (0.0, -0.38, 0.035), CLOTH, round=0.35),                 # pompa
            R((0.07, 0.26, 0.1), (0.0, 0.18, 0.04), CLOTH, round=0.3),
            R((0.075, 0.04, 0.12), (0.0, 0.3, 0.02), G_DARK, round=0.35),
            R((0.03, 0.08, 0.03), (0.0, -0.1, 0.145), VISOR, round=0.4),
        ],
        "WPN_SniperRifle": grip() + [
            R((0.08, 0.42, 0.12), (0.0, -0.12, 0.07), G_GUN, round=0.25),
            limb((0.0, -0.32, 0.09), (0.0, -0.9, 0.09), 0.024, 0.02, G_GUN, seg=10),
            T((0.075, 0.075, 0.2), (0.0, -0.98, 0.09), G_DARK, rot=(90, 0, 0), seg=10),               # peredam suara panjang
            T((0.08, 0.08, 0.02), (0.0, -0.9, 0.09), ACCENT, rot=(90, 0, 0), seg=10),
            R((0.07, 0.32, 0.12), (0.0, 0.24, 0.04), CLOTH, round=0.3),
            R((0.07, 0.06, 0.06), (0.0, 0.18, 0.13), CLOTH, round=0.4),                   # sandaran pipi
            T((0.07, 0.07, 0.3), (0.0, -0.12, 0.2), G_DARK, rot=(90, 0, 0), seg=10),
            T((0.09, 0.09, 0.06), (0.0, -0.28, 0.2), G_DARK, rot=(90, 0, 0), seg=10),
            T((0.07, 0.07, 0.01), (0.0, -0.31, 0.2), VISOR, rot=(90, 0, 0), seg=10),
            limb((0.02, -0.6, 0.06), (0.07, -0.66, -0.12), 0.012, 0.01, G_GUN, seg=6),      # bipod
            limb((-0.02, -0.6, 0.06), (-0.07, -0.66, -0.12), 0.012, 0.01, G_GUN, seg=6),
        ],
        "WPN_HeavyCannon": [
            T((0.17, 0.17, 0.7), (0.0, -0.32, 0.1), G_GUN, rot=(90, 0, 0), seg=12),
            T((0.21, 0.21, 0.1), (0.0, -0.68, 0.1), G_DARK, rot=(90, 0, 0), taper=1.15, seg=12),
            T((0.09, 0.09, 0.02), (0.0, -0.735, 0.1), VISOR, rot=(90, 0, 0), seg=12),
            T((0.2, 0.2, 0.04), (0.0, -0.2, 0.1), ACCENT, rot=(90, 0, 0), seg=12),
            T((0.2, 0.2, 0.04), (0.0, -0.45, 0.1), ACCENT, rot=(90, 0, 0), seg=12),
            T((0.24, 0.24, 0.14), (0.0, 0.02, -0.07), G_DARK, rot=(0, 90, 0), seg=14),     # drum
            R((0.05, 0.07, 0.15), (0.0, 0.0, -0.03), STRAP, round=0.35),
            R((0.07, 0.24, 0.07), (0.0, -0.24, 0.22), CLOTH, round=0.35),                  # pegangan atas
            R((0.16, 0.14, 0.05), (0.0, 0.1, 0.16), ARMOR, round=0.35),
        ],
    }
    return {name: scaled(prims, 1.35) for name, prims in raw.items()}


# ----------------------------------------------------------------------------
# 6. Auto-Turret — kaki di origin, tinggi +-1.2 m, laras ke -Y.
# ----------------------------------------------------------------------------
def turret():
    prims = [
        T((0.5, 0.5, 0.12), (0.0, 0.0, 0.2), G_DARK, seg=14),
        T((0.2, 0.2, 0.42), (0.0, 0.0, 0.46), G_MID, taper=0.85, seg=12),
        T((0.4, 0.4, 0.08), (0.0, 0.0, 0.66), METAL, seg=14),
        R((0.62, 0.62, 0.4), (0.0, 0.03, 0.88), ARMOR, round=0.25),
        R((0.66, 0.36, 0.08), (0.0, -0.08, 1.1), CLOTH, round=0.4),
        R((0.34, 0.06, 0.11), (0.0, -0.32, 0.93), G_DARK, round=0.4),
        R((0.26, 0.04, 0.06), (0.0, -0.345, 0.93), VISOR, round=0.45),
        R((0.2, 0.26, 0.24), (0.4, 0.06, 0.86), METAL, round=0.3),                       # kotak amunisi
        R((0.14, 0.02, 0.06), (0.4, -0.08, 0.92), ACCENT, round=0.4),
        limb((-0.2, 0.18, 1.12), (-0.2, 0.2, 1.4), 0.015, 0.01, METAL, seg=6),
        S((0.06, 0.06, 0.06), (-0.2, 0.2, 1.41), VISOR, seg=8),
    ]
    for x in (0.11, -0.11):
        prims += [
            limb((x, -0.3, 0.8), (x, -0.86, 0.8), 0.035, 0.03, G_DARK, seg=8),
            T((0.1, 0.1, 0.12), (x, -0.84, 0.8), METAL, rot=(90, 0, 0), seg=10),
            T((0.11, 0.11, 0.06), (x, -0.5, 0.8), METAL, rot=(90, 0, 0), seg=10),
        ]
    for angle in (0.0, 120.0, 240.0):  # kaki tripod
        a = math.radians(angle)
        top = (math.sin(a) * 0.15, math.cos(a) * 0.15, 0.22)
        foot = (math.sin(a) * 0.5, math.cos(a) * 0.5, 0.04)
        prims += [limb(top, foot, 0.04, 0.035, STRAP, seg=8),
                  R((0.14, 0.14, 0.05), (foot[0], foot[1], 0.025), G_DARK, round=0.4)]
    return {"DEP_AutoTurret": prims}


# ----------------------------------------------------------------------------
# 7. Mutasi alien — origin = socket Crabman v2.
# ----------------------------------------------------------------------------
def mutations():
    leap = sym(lambda s: [
        limb((0.24 * s, 0.14, 0.02), (0.36 * s, 0.5, 0.38), 0.075, 0.06, SKIN, seg=8),   # paha naik ke belakang
    ] + chitin((0.36 * s, 0.5, 0.38), (0.4 * s, 0.62, -0.46), 0.06, ARMOR) + [
        limb((0.36 * s, 0.5, 0.38), (0.4 * s, 0.62, -0.46), 0.06, 0.035, SKIN, seg=8),  # betis ke lantai
    ] + [(k, sz, (at[0], at[1], at[2] - 0.56), c, r, sg, ex) for k, sz, at, c, r, sg, ex in
         crab_foot((0.4 * s, 0.62), (0.6 * s, -0.4))] + [
        K((0.08, 0.08, 0.2), (0.36 * s, 0.6, 0.46), ACCENT, rot=(-40, 0, 0), seg=6),    # duri lutut
    ])
    plating = sym(lambda s: [
        R((0.08, 0.7, 0.38), (0.52 * s, 0.0, 0.32), ARMOR, rot=(0, 14 * s, 0), round=0.3),
        R((0.09, 0.56, 0.06), (0.55 * s, 0.0, 0.5), METAL, rot=(0, 14 * s, 0), round=0.4),
        S((0.07, 0.07, 0.07), (0.57 * s, -0.22, 0.3), METAL, seg=8),
        S((0.07, 0.07, 0.07), (0.57 * s, 0.22, 0.3), METAL, seg=8),
    ]) + [R((0.5, 0.07, 0.18), (0.0, -0.3, 0.14), ARMOR, rot=(-15, 0, 0), round=0.4)]  # pelat perut
    return {
        "MUT_HeadCarapace": [
            D((0.46, 0.42, 0.24), (0.0, 0.0, -0.06), ARMOR, seg=12),
            R((0.36, 0.1, 0.06), (0.0, -0.17, -0.03), ARMOR, rot=(-30, 0, 0), round=0.45),  # alis tulang
            K((0.08, 0.08, 0.24), (0.12, 0.06, 0.08), ACCENT, rot=(-30, 20, 0), seg=6),
            K((0.08, 0.08, 0.24), (-0.12, 0.06, 0.08), ACCENT, rot=(-30, -20, 0), seg=6),
            K((0.1, 0.1, 0.32), (0.0, 0.1, 0.1), ACCENT, rot=(-40, 0, 0), seg=6),
        ],
        "MUT_AcidSpitter": [
            S((0.36, 0.36, 0.32), (0.0, 0.04, 0.14), CLOTH, seg=12),
            S((0.18, 0.18, 0.16), (0.12, 0.0, 0.26), G_GLOW, seg=10),                        # bisul racun menyala
            S((0.12, 0.12, 0.1), (-0.08, 0.12, 0.28), G_GLOW, seg=8),
            limb((-0.08, -0.06, 0.22), (-0.14, -0.46, 0.3), 0.06, 0.045, SKIN, seg=8),
            T((0.15, 0.15, 0.12), (-0.14, -0.5, 0.31), CLOTH, rot=(-80, 0, 0), taper=1.4, seg=10),
            S((0.08, 0.08, 0.08), (-0.14, -0.57, 0.32), G_GLOW, seg=8),
        ],
        "MUT_LeapLegs": leap,
        "MUT_BlastPlating": plating,
        "MUT_FireGland": [
            S((0.26, 0.26, 0.22), (0.0, 0.1, 0.1), VISOR, seg=12),
            S((0.16, 0.16, 0.14), (0.09, 0.18, 0.2), ACCENT, seg=10),
            limb((0.0, 0.02, 0.12), (0.0, -0.12, 0.2), 0.035, 0.03, G_DARK, seg=8),
            T((0.08, 0.08, 0.05), (0.0, -0.14, 0.21), G_DARK, rot=(-60, 0, 0), taper=1.3, seg=10),
            R((0.24, 0.04, 0.04), (0.0, 0.1, 0.21), ARMOR, round=0.45),
        ],
    }


# ----------------------------------------------------------------------------
# 8. Ratu Induk (boss 2x2) — satu FBX per organ, origin = pusat organ.
# ----------------------------------------------------------------------------
def boss():
    floor = -0.9  # organ inti di y_u = -0.1 → lantai z_b = -1 - (-0.1)
    core = [
        S((2.7, 2.7, 1.3), (0.0, 0.1, -0.15), SKIN, seg=16),                     # perut
        D((3.0, 2.9, 1.7), (0.0, 0.15, 0.05), ARMOR, rot=(-4, 0, 0), seg=18),     # karapas besar
        D((2.0, 1.9, 1.5), (0.0, 0.35, 0.35), ARMOR, rot=(-6, 0, 0), seg=16),     # lempeng atas
        T((3.05, 2.95, 0.08), (0.0, 0.15, 0.06), ACCENT, seg=18),                # bibir karapas
        S((1.5, 1.0, 0.9), (0.0, -1.2, -0.05), SKIN, seg=14),                     # kepala depan
        D((1.3, 0.8, 0.5), (0.0, -1.2, 0.18), ARMOR, rot=(-12, 0, 0), seg=14),    # pelindung kepala
        S((0.16, 0.16, 0.16), (0.35, -1.62, 0.1), VISOR, seg=10),                 # mata
        S((0.16, 0.16, 0.16), (-0.35, -1.62, 0.1), VISOR, seg=10),
        S((0.11, 0.11, 0.11), (0.6, -1.5, 0.18), VISOR, seg=8),
        S((0.11, 0.11, 0.11), (-0.6, -1.5, 0.18), VISOR, seg=8),
        K((0.16, 0.12, 0.5), (0.25, -1.72, -0.32), G_DARK, rot=(150, 0, 10), seg=8),   # mandibula
        K((0.16, 0.12, 0.5), (-0.25, -1.72, -0.32), G_DARK, rot=(150, 0, -10), seg=8),
    ]
    for x, h in ((-0.7, 0.55), (0.0, 0.8), (0.7, 0.55)):                       # duri punggung
        core.append(K((0.28, 0.28, h), (x, 0.55, 1.0 + h * 0.3), G_GLOW, rot=(20, -x * 15, 0), seg=8))  # duri energi
    for x, y in ((0.9, 0.9), (-0.9, 0.9), (0.5, -0.3), (-0.5, -0.3)):          # pustul menyala
        core.append(S((0.2, 0.2, 0.14), (x, y, 0.78 - abs(y) * 0.12), VISOR, seg=8))
    for side in (1.0, -1.0):                                                    # 3 pasang kaki beruas
        for y in (-0.45, 0.35, 1.1):
            hip = (1.2 * side, y, -0.25)
            knee = (1.75 * side, y + 0.05, 0.1)
            foot = (1.95 * side, y + 0.1, floor + 0.08)
            core += [limb(hip, knee, 0.16, 0.13, SKIN, seg=10)]
            core += chitin(hip, knee, 0.16, ARMOR, cover=0.35)                      # pelat paha
            core += chitin(knee, foot, 0.13, ARMOR, cover=0.4)                      # pelat lutut tumpuk
            core += [limb(knee, foot, 0.13, 0.09, SKIN, seg=10)]
            core += [(k, tuple(v * 1.9 for v in sz), (at[0], at[1], floor + at[2] * 1.9), c, r, sg, ex)
                     for k, sz, at, c, r, sg, ex in crab_foot((foot[0], foot[1]), (side * 0.8, -0.3))]
    crown = [
        S((0.86, 0.86, 0.56), (0.0, 0.0, -0.04), SKIN, seg=16),                  # otak
        R((0.06, 0.7, 0.04), (0.0, 0.0, 0.23), CLOTH_DARK, round=0.45),          # lekuk otak
        R((0.5, 0.05, 0.04), (0.0, 0.12, 0.2), CLOTH_DARK, round=0.45),
        T((1.02, 1.02, 0.14), (0.0, 0.0, -0.24), ARMOR, seg=18),                 # cincin dasar
        T((1.08, 1.08, 0.04), (0.0, 0.0, -0.16), ACCENT, seg=18),
    ]
    for i in range(7):
        a = math.radians(i * (360.0 / 7.0))
        h = 0.62 if i == 0 else 0.42
        crown.append(K((0.15, 0.15, h), (math.sin(a) * 0.45, -math.cos(a) * 0.45, -0.1 + h * 0.45),
                       VISOR, rot=(22 * math.cos(a), 22 * math.sin(a), 0), seg=5))
    cannon = [
        S((0.6, 0.7, 0.6), (0.0, 0.42, 0.0), ARMOR, seg=14),                      # pangkal otot
        limb((0.0, 0.3, 0.0), (0.0, -0.6, 0.0), 0.21, 0.17, CLOTH, seg=14),       # tabung asam
        T((0.5, 0.5, 0.07), (0.0, 0.0, 0.0), ARMOR, rot=(90, 0, 0), seg=14),      # rusuk
        T((0.46, 0.46, 0.07), (0.0, -0.28, 0.0), ARMOR, rot=(90, 0, 0), seg=14),
        T((0.42, 0.42, 0.18), (0.0, -0.64, 0.0), ARMOR, rot=(90, 0, 0), taper=1.5, seg=14),  # moncong mekar
        T((0.3, 0.3, 0.04), (0.0, -0.74, 0.0), G_GLOW, rot=(90, 0, 0), seg=14),           # moncong menyala
        S((0.24, 0.24, 0.22), (0.0, 0.06, 0.24), G_GLOW, seg=10),                 # kantung asam menyala
        S((0.16, 0.16, 0.14), (0.12, -0.18, 0.2), G_GLOW, seg=8),
    ]
    # Cakar kiri: sisi luar = +X Blender. Organ di y_u = -0.35 → lantai z_b = -0.65.
    claw = [
        S((0.5, 0.5, 0.46), (-0.15, 0.1, 0.32), ARMOR, seg=12),                    # bahu
        limb((-0.1, 0.1, 0.3), (0.25, -0.05, 0.42), 0.15, 0.12, SKIN, seg=10),     # lengan atas keluar
    ] + chitin((-0.1, 0.1, 0.3), (0.25, -0.05, 0.42), 0.15, ARMOR, cover=0.45) + \
        chitin((0.25, -0.05, 0.42), (0.18, -0.35, -0.42), 0.12, ARMOR, cover=0.35) + [  # pelat siku tumpuk
        limb((0.25, -0.05, 0.42), (0.18, -0.35, -0.42), 0.12, 0.09, SKIN, seg=10),  # lengan bawah turun
        S((0.3, 0.36, 0.26), (0.18, -0.38, -0.46), ARMOR, seg=12),                  # pergelangan
        K((0.18, 0.12, 0.5), (0.24, -0.66, -0.5), ACCENT, rot=(-95, 0, -8), seg=8),  # bilah cakar
        K((0.14, 0.1, 0.36), (0.06, -0.6, -0.55), ACCENT, rot=(-100, 0, 12), seg=8),
        K((0.12, 0.12, 0.42), (-0.12, 0.2, 0.66), ACCENT, rot=(-20, -20, 0), seg=6),  # duri bahu
    ]
    sac = [
        S((0.92, 0.92, 0.86), (0.0, 0.0, -0.08), SKIN, seg=14),
        D((0.7, 0.66, 0.3), (0.0, 0.08, 0.22), ARMOR, rot=(-10, 0, 0), seg=14),           # pelat chitin atas
        S((0.5, 0.5, 0.46), (0.28, 0.2, 0.22), SKIN, seg=12),
        S((0.24, 0.24, 0.24), (0.32, -0.3, 0.06), G_GLOW, seg=10),
        S((0.22, 0.22, 0.22), (-0.3, -0.26, -0.04), VISOR, seg=10),
        S((0.2, 0.2, 0.2), (0.02, -0.4, -0.28), G_GLOW, seg=10),
        S((0.18, 0.18, 0.18), (-0.2, 0.3, 0.24), VISOR, seg=10),
        S((0.16, 0.16, 0.16), (0.4, 0.1, -0.2), G_GLOW, seg=10),
        limb((-0.1, -0.44, 0.24), (0.1, -0.4, -0.36), 0.03, 0.025, CLOTH, seg=6),  # urat
        limb((0.44, -0.1, 0.28), (0.36, -0.2, -0.3), 0.03, 0.025, CLOTH, seg=6),
        T((0.56, 0.56, 0.14), (0.0, 0.0, -0.58), G_DARK, taper=0.7, seg=12),       # tangkai ke lantai
    ]
    return {"BOSS_Core": (core, False), "BOSS_Crown": (crown, False), "BOSS_Cannon": (cannon, False),
            "BOSS_ClawL": (claw, False), "BOSS_ClawR": (claw, True), "BOSS_Sac": (sac, False)}


# ----------------------------------------------------------------------------
# Ekspor
# ----------------------------------------------------------------------------
def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    model_dir = argv[0] if len(argv) > 0 else os.path.join(os.path.dirname(bpy.data.filepath or "."), "Models")
    blend_path = argv[1] if len(argv) > 1 else ""
    return model_dir, blend_path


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


def triangle_count(root):
    return sum(sum(len(p.vertices) - 2 for p in o.data.polygons)
               for o in [root] + list(root.children_recursive) if o.type == 'MESH')


def export_fbx(root, folder):
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, root.name + ".fbx")
    bpy.ops.object.select_all(action='DESELECT')
    root.select_set(True)
    for child in root.children_recursive:
        child.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'EMPTY', 'MESH'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        use_mesh_modifiers=True, mesh_smooth_type='OFF',  # 'OFF' = ekspor normal halus/tajam apa adanya
        add_leaf_bones=False, bake_anim=False, path_mode='AUTO')
    return path


def build_all(material):
    """Semua root: model dasar dulu, lalu aksesori produksi → list (root, subfolder)."""
    roots = [(build_soldier(material), ""), (build_crabman(material), "")]
    for group in (weapons(), helmets(), backpacks(), turret(), mutations()):
        for name, prims in group.items():
            roots.append((asset(name, prims, material), "" if name == "WPN_AssaultRifle" else "Production"))
    for name, (prims, mirror) in boss().items():
        roots.append((asset(name, prims, material, mirror_x=mirror), "Production"))
    return roots


def main():
    model_dir, blend_path = parse_args()
    reset_scene()
    roots = build_all(palette_material())
    bpy.context.view_layer.update()

    report = []
    for root, sub in roots:
        export_fbx(root, os.path.join(model_dir, sub) if sub else model_dir)
        report.append(f"{root.name}={triangle_count(root)}")

    for i, (root, _) in enumerate(roots):
        root.location = ((i % 8) * 1.4, (i // 8) * 1.8, 0.0)
    if blend_path:
        os.makedirs(os.path.dirname(blend_path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    print(f"[TBT] {len(roots)} FBX -> {model_dir} | tris: " + ", ".join(report))


if __name__ == "__main__":
    main()
