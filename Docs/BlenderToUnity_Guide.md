# Panduan Blender → Unity (Tahap 17)

Panduan ini untuk model yang kamu buat sendiri di Blender: prajurit, alien, boss 2x2, senjata, cover, barel, sarang, lantai, dropship. Semua angka di sini sudah dipakai oleh kode (`Scripts/Visuals`, `Boss/BossFactory`). Kalau nama atau skalanya cocok, model langsung "masuk" tanpa mengubah kode.

Gaya visual yang dituju: stylized/chunky ala Mario+Rabbids dan Chimera Squad. Bentuknya tebal dan terbaca dari kamera atas HP. Tidak pakai tekstur detail. Warna datang dari **satu atlas palet 256x256**.

---

## 1. Pengaturan scene Blender

| Item | Nilai |
|---|---|
| Unit System | Metric, Unit Scale **1.0** (1 BU = 1 m) |
| Tinggi prajurit | ±**2.0 m** dari telapak kaki ke puncak kepala (sama dengan hitbox) |
| Origin model | **Di antara kaki, di lantai** (0,0,0). Kode menaruh model di `localPosition (0,-1,0)` karena pivot unit ada di tengah badan |
| Arah hadap | **-Y di Blender** (Front view). Setelah ekspor FBX dengan setting di bawah, ini menjadi **+Z Unity** |
| Ukuran tile | 2 x 2 m. Boss 2x2 = 4 x 4 m, origin di tengah kotak |
| Transform | Ctrl+A → **All Transforms** sebelum ekspor (rotasi 0, skala 1) |

## 2. Ekspor FBX

File → Export → FBX:
- **Apply Scalings: FBX Units Scale**
- **Forward: -Z Forward**, **Up: Y Up**
- Centang **Apply Transform** (eksperimental, tapi menghilangkan rotasi -90° X di Unity)
- Object Types: Armature + Mesh (tanpa Camera/Light)
- Armature: matikan **Add Leaf Bones**
- Geometry: Smoothing **Face**, centang **Apply Modifiers**

Import di Unity (pilih FBX → Inspector):
- Model: Scale Factor 1, **Convert Units** dicentang, Read/Write **mati** (hemat RAM), Mesh Compression Medium
- Rig: **Humanoid** untuk prajurit (agar animasi Mixamo bisa di-retarget), **Generic** untuk alien/boss
- Materials: **None** (material palet dipasang manual, satu untuk semua)

## 3. Penamaan wajib (dibaca kode)

### Mesh anggota tubuh (limb system)
Setiap bagian tubuh adalah **objek mesh terpisah** (boleh di-skin ke armature yang sama). Saat limb hancur, mesh itu disembunyikan dan efek pecahan keluar.

| BodyPartType | Nama objek mesh |
|---|---|
| Head | `Limb_Head` |
| Torso | `Limb_Torso` |
| LeftArm | `Limb_ArmL` |
| RightArm | `Limb_ArmR` (senjata ikut hilang saat hancur) |
| Legs | `Limb_Legs` |

Nama bisa diubah di `UnitVisualProfile → Limb Mesh Names` kalau perlu.

Tips: beri "tunggul" kecil (mis. leher/bahu berwarna gelap) di mesh **Torso**, supaya saat kepala/tangan hilang tidak terlihat bolong.

### Socket aksesori
Buat **Empty** (atau tulang) dengan nama berikut. Kalau tidak ada, kode memakai tulang Mixamo.

| Socket | Nama Empty | Fallback Mixamo | Isi |
|---|---|---|---|
| Head | `Socket_Head` | `mixamorig:Head` | 4 helm, mutasi Karapas Kepala |
| Back | `Socket_Back` | `mixamorig:Spine2` | 3 ransel, mutasi Kelenjar Asam |
| Weapon | `Socket_Weapon` | `mixamorig:RightHand` | senjata (per WeaponDefinition) |
| Legs | `Socket_Legs` | `mixamorig:Hips` | mutasi Kaki Lompat |

Posisikan dan putar Empty supaya aksesori yang di-parent dengan transform (0,0,0) sudah pas. Model aksesori dibuat dengan **origin = titik tempel** (helm: origin di dasar helm/ubun-ubun; senjata: origin di genggaman, laras menghadap +Z Unity).

### Rig Mixamo
Untuk animasi, upload FBX prajurit (tanpa aksesori) ke Mixamo, lalu download dengan **"Without Skin"** untuk tiap animasi (Idle, Walk, Run, Aim, Shoot, Hit, Death). Nama tulang `mixamorig:*` jangan diubah karena dipakai sebagai fallback socket. Jangan rename armature setelah rigging.

## 4. Atlas palet (warna)

- File: `Assets/_Project/Art/Palette/PAL_Units.png` (dibuat oleh **Setup Tahap 17**). Ukurannya 256x256, terdiri dari 16x16 sel, tiap sel 16 px.
- **Baris** = varian kelas (0 alien, 1..10 kelas prajurit, 15 netral). **Kolom** = slot warna yang sama di semua baris:

| Kolom | Slot |
|---|---|
| 0 | kulit |
| 1 | kain utama (warna kelas) |
| 2 | kain gelap |
| 3 | pelat armor |
| 4 | logam |
| 5 | kulit/strap |
| 6 | visor/emisif |
| 7 | aksen |
| 8-15 | ramp abu-abu |

- Di Blender, UV setiap face (atau pulau UV) **diperkecil jadi titik/area kecil di tengah sel kolom yang diinginkan pada BARIS 0** (bawah atlas, V 0..0.0625). Tidak perlu unwrap rapi: select face → UV → Scale 0 → geser ke tengah sel.
- Di Unity cukup satu Material (shader toon nanti) dengan atlas ini, tiling (1,1) offset (0,0). `PaletteMaterialCache` menggeser UV ke baris kelas: satu model bisa dipakai untuk 10 kelas.
- Mau warna baru? Edit PNG-nya (Point filter, tanpa mipmap, tanpa kompresi). Jangan pakai gradasi di dalam sel.

## 5. Budget poligon (Android mid-range, 8 vs 12 unit di layar)

| Aset | Tris | Catatan |
|---|---|---|
| Prajurit (badan + 5 limb) | 2.500–4.000 | maks 30 tulang, 4 bone weight per vertex |
| Helm / ransel | 150–400 | |
| Senjata | 300–800 | |
| Alien Crabman | 2.500–4.000 | + mutasi 150–400 per bagian |
| Boss 2x2 (7 organ) | 10.000–15.000 total | tiap organ = objek terpisah |
| Cover setengah / penuh | 200–600 | buat 2-3 varian per biome |
| Barel meledak | 150–300 | |
| Sarang alien | 1.500–3.000 | |
| Tile lantai (3 varian) | 2–100 | 2 x 2 m, tepi rata agar menyambung |
| Dropship | 3.000–5.000 | hanya di Geoscape |

Target satu layar pertempuran: < 150k tris, < 100 draw call (SRP Batcher/instancing membantu karena material sama).

## 6. Boss 2x2

- Satu file FBX per organ: `BOSS_Core`, `BOSS_Crown`, `BOSS_Cannon`, `BOSS_ClawL`, `BOSS_ClawR`, `BOSS_SacL`, `BOSS_SacR`. Origin tiap organ = posisi lokal organ itu terhadap pusat boss (lihat tabel di Docs/Tahap1-Setup.md, Tahap 16).
- Isi field **Visual Prefab** per organ di `BOSS_BroodQueen` (Inspector). Hitbox primitive tetap dipakai untuk peluru tapi tidak digambar. Saat organ hancur, model disembunyikan dan "tunggul" gelap tampil.

## 7. Prop lingkungan (dipakai Tahap 18, BiomeThemeSO)

| Prop | Nama file | Ukuran |
|---|---|---|
| Cover setengah | `ENV_<Biome>_CoverHalf_##` | 2 x ±1 x 0.6 m (tinggi pinggang) |
| Cover penuh | `ENV_<Biome>_CoverFull_##` | 2 x ±2.2 x 0.8 m |
| Barel | `ENV_Barrel_##` | Ø0.8 x 1.1 m |
| Sarang | `ENV_Nest_##` | muat di 2x2 tile |
| Lantai | `ENV_<Biome>_Floor_A/B/C` | 2 x 2 m, origin di tengah, permukaan di Y=0 |
| Dropship | `GEO_Dropship` | ±8 m panjang, hadap +Z |

Cover/barel yang bisa hancur: buat juga varian rusak `_Broken`.

## 8. Checklist sebelum ekspor

1. Skala 1, transform sudah di-apply, origin benar.
2. Nama `Limb_*` dan `Socket_*` sesuai.
3. UV semua face ada di baris 0 atlas.
4. Tidak ada n-gon aneh, normal menghadap keluar (Overlay → Face Orientation biru).
5. Jumlah tris di bawah budget (Overlay → Statistics).
6. Ekspor dengan preset di bagian 2, lalu taruh FBX di `Assets/_Project/Art/Models/<Kategori>/`.
7. Di Unity: isi `Model Prefab` di `VP_Humanoid` / `VP_Alien`, lalu ganti prefab placeholder `HLM_*`, `BPK_*`, `WPN_*`, `MUT_*` dengan model kamu (tetap pakai nama yang sama agar referensi tidak putus).
