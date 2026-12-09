# Tahap 1: Cara Pasang & Tes di Scene

Proyek: Unity 6000.6, Built-in Render Pipeline, Active Input Handling = **Input Manager (Old)**.
Script tidak butuh package tambahan (tanpa TextMeshPro, tanpa Input System package).

## Cara cepat (otomatis)
`Scripts/Editor/Stage1SceneSetup.cs` membangun semuanya sendiri:
- Saat Unity selesai kompilasi dan `Assets/_Project/Scenes/Battle_Test.unity` belum ada, setup berjalan otomatis.
- Untuk membangun ulang: menu **Tools > Turn Based Tactics > Setup Tahap 1 Scene**.

Langkah manual di bawah ini menjelaskan apa yang dibuat script tersebut.

## 1. Layer
**Edit > Project Settings > Tags and Layers**, isi:
- User Layer 6: `Ground`
- User Layer 7: `Obstacle`

## 2. Scene baru
**File > New Scene (Basic Built-in)**, simpan ke `Assets/_Project/Scenes/Battle_Test.unity`.

## 3. Lantai
1. **GameObject > 3D Object > Plane**, nama `Ground`.
2. Position `(9, 0, 9)`, Scale `(2, 1, 2)` → menutupi 20×20 unit (grid 10×10 dengan cell 2).
3. Layer: `Ground`.

## 4. LevelGrid
1. **Create Empty** → nama `LevelGrid`, Position `(0, 0, 0)` (= tengah tile 0,0).
2. Add Component **LevelGrid**:
   - Width `10`, Height `10`, Cell Size `2`
   - Obstacle Layer Mask: centang `Obstacle`
   - Show Debug Labels: ✔, Draw Gizmos: ✔
3. Garis grid cyan langsung terlihat di Scene view (Gizmos), bahkan sebelum Play.

## 5. GridSystemVisual
1. Buat Material: klik kanan `Assets/_Project/Art/Materials` > Create > Material, nama `M_GridTile`,
   Shader = **Sprites/Default**.
2. **Create Empty** → `GridSystemVisual`, Position `(0, 0, 0)`.
3. Add Component **GridSystemVisual** (MeshFilter & MeshRenderer ikut otomatis), Tile Material = `M_GridTile`.

## 6. Input & Kamera
1. **Create Empty** → `InputReader`, Add Component **TacticalInputReader**.
2. **Create Empty** → `CameraRig`, Position `(9, 0, 9)` (tengah grid), Add Component **CameraController**.
3. Drag **Main Camera** ke dalam `CameraRig` (jadi child). Reset Transform-nya tidak perlu, script yang mengatur.
4. Di CameraController, drag Main Camera ke slot **Camera Transform**.
5. (Disarankan) Main Camera > Clipping Planes Far = `200`.

## 7. Obstacle & Unit dummy
1. 3D Object > Cube, Position `(6, 1, 6)`, Scale `(2, 2, 2)`, Layer **Obstacle**. Buat 2–3 cube lagi di posisi kelipatan 2.
2. 3D Object > Capsule, Position `(2, 1, 4)`, nama `TestUnit`, Add Component **DebugGridOccupant**.

## 8. GridTester
**Create Empty** → `GridTester`, Add Component **GridTester**, drag `CameraRig` ke slot Camera Controller.

## 9. Play & cek
| Cek | Hasil yang diharapkan |
|---|---|
| Label | Setiap tile menampilkan `(x, z)` |
| Obstacle | Tile di bawah cube merah + label `OBSTACLE` |
| Unit | Tile Capsule kuning + label `TestUnit` |
| Hover | Kursor di atas tile → tile biru |
| Klik | Tile hijau, Console: `[GridTester] Tile (x, z) ...` |
| Shift + klik | Toggle obstacle di tile itu |
| Geser Capsule (Scene view, saat Play) | Kuning pindah ke tile baru |
| Drag kiri/tengah, WASD | Kamera geser; tidak bisa keluar jauh dari grid |
| Drag kanan, Q/E | Kamera berputar |
| Scroll, R/F | Zoom; sudut kamera makin landai saat dekat |

## 10. Tes di Android
- **Unity Remote 5**: Edit > Project Settings > Editor > Device = Any Android Device, sambungkan HP via USB.
- Atau **File > Build Profiles > Android > Build And Run**.
- Cek: 1 jari drag = geser, tap = pilih tile, 2 jari putar = rotasi, pinch = zoom.
  Jika arah putar terasa terbalik, centang **Invert Twist** di CameraController.

## Catatan performa
- Grid visual = 1 mesh / 1 draw call; warna di-update hanya saat tile berubah.
- Label debug (`TextMesh`) = 1 GameObject per tile. Matikan **Show Debug Labels** untuk build.
- Picking tile memakai `Plane.Raycast` (tanpa Physics) selama map datar.

---

# Tahap 2: Unit, Action Points & Pathfinding A*

Setup otomatis: `Scripts/Editor/Stage2SceneSetup.cs` (jalan sekali bila `UD_Assault.asset` belum ada,
atau lewat **Tools > Turn Based Tactics > Setup Tahap 2 (Unit & Pathfinding)**). Yang dibuat:
- `ScriptableObjects/UnitClasses/UD_Assault.asset` dan `ScriptableObjects/Enemies/UD_Crabman.asset`
- Root `Units`: `Assault_A` (1,1), `Assault_B` (2,0), `Crabman_1` (8,8, musuh)
- `TurnSystem`, `UnitActionSystem` (terhubung ke CameraRig), `DebugTurnHud`
- `GridTester` tidak lagi menangani tap (hanya hover)

| Script | Fungsi |
|---|---|
| `UnitDefinition` | ScriptableObject: nama, AP maks (4), tile per AP (3), kecepatan |
| `Unit` | AP, posisi grid, gerak per waypoint, `MoveCostMultiplier` (untuk kaki rusak nanti) |
| `GridPathfinder` | A* 8 arah (lurus 10, diagonal 14, larangan potong sudut) + flood fill jangkauan, buffer dipakai ulang |
| `UnitActionSystem` | Tap unit = pilih, tap tile = preview jalur + biaya AP, tap lagi = jalan |
| `TurnSystem` | Nomor giliran, End Turn mengisi ulang AP |
| `DebugTurnHud` | HUD IMGUI sementara + tombol END TURN (Enter di Editor) |
| `ScreenInputBlocker` | Tap di tombol HUD tidak tembus ke grid |

## Tes
| Cek | Hasil |
|---|---|
| Play | Unit biru pertama terpilih otomatis, tile berwarna per AP (biru muda = 1 AP ... ungu = 4 AP) |
| Tap tile | Jalur kuning + "Gerak: X AP" di HUD |
| Tap tile yang sama | Unit berjalan, AP berkurang, jangkauan mengecil |
| Tap unit biru lain | Seleksi pindah, kamera fokus ke unit |
| END TURN / Enter | Giliran +1, AP semua unit kembali 4 |

---

# Tahap 3: Cover & Line of Sight

Setup otomatis: `Scripts/Editor/Stage3SceneSetup.cs` (jalan sekali bila `M_HalfCover.mat` belum ada,
atau **Tools > Turn Based Tactics > Setup Tahap 3 (Cover & LoS)**). Yang dibuat:
- `CoverObject` (Full) di semua kubus `Obstacles`
- Root `HalfCovers`: tembok rendah 1 m (Half cover) di (8,7), (9,7), (4,5), (5,5), (1,3)
- Musuh `Crabman_2` di (6,8) di balik tembok penuh (6,7)
- `LineOfSightSystem` (Blocking Layers = Obstacle) dan `CombatPreviewVisual`

| Script | Fungsi |
|---|---|
| `CoverType` / `CoverObject` | Tandai obstacle sebagai Half/Full cover (tanpa komponen = Full) |
| `LevelGrid.ScanObstacles` | Sekarang juga membaca tingkat cover tiap tile (`OverlapBoxNonAlloc`) |
| `CoverSystem` | Cover per sisi tile, cover terhadap penyerang (dot product + ambang flanking) |
| `LineOfSightSystem` | 6 `Physics.Linecast` dari mata (1.6 m) ke kepala/dada/bahu/pinggang/kaki target |
| `CombatPreviewVisual` | Perisai cover di tepi tile + garis LoS & label ke tiap musuh (ObjectPool) |

## Tes
| Cek | Hasil |
|---|---|
| Play | Garis dari unit terpilih ke tiap musuh: hijau = terlihat penuh, kuning = sebagian, merah = tertutup |
| Tap tile di sebelah tembok | Perisai kuning (Half) / biru (Full) di sisi tile + garis LoS dihitung dari posisi tujuan |
| Tap musuh | Console: `[LoS] ... x/6 titik tubuh terlihat, cover musuh, cover kamu` |

---

# Tahap 4: Free-Aim & Balistik

Setup otomatis: `Scripts/Editor/Stage4SceneSetup.cs` (jalan sekali bila `WD_AssaultRifle.asset` belum ada,
atau **Tools > Turn Based Tactics > Setup Tahap 4 (Free-Aim)**). Yang dibuat:
- Layer 8 `Unit`; semua unit dipindah ke layer ini
- `WeaponDefinition` `WD_AssaultRifle` (2 AP, burst 3 peluru, 30 dmg, spread 2.5°, 70 m/s, jarak 60 m), dipasang ke UnitDefinition
- HP: Assault 120, Crabman 100
- `ProjectilePool` (prewarm 12, tracer TrailRenderer) dan `FreeAimController` (Hit Mask = Ground | Obstacle | Unit)

| Script | Fungsi |
|---|---|
| `WeaponDefinition` | ScriptableObject data senjata |
| `IDamageable` / `Unit.TakeDamage` | HP, event OnDamaged/OnDied, unit mati dilepas dari grid |
| `Projectile` | Peluru tanpa Rigidbody: tiap frame `Physics.Raycast` sepanjang langkah gerak (tidak tembus objek tipis) |
| `ProjectilePool` | `UnityEngine.Pool.ObjectPool`, tanpa Instantiate saat menembak |
| `FreeAimController` | Kamera over-shoulder, drag untuk membidik, reticle lingkaran spread, estimasi hit Monte Carlo 48 sampel, burst coroutine |
| `CameraController.SetOverridePose` | Blend halus antara kamera taktis dan kamera bidik |

## Tes
| Cek | Hasil |
|---|---|
| Tap musuh | Kamera zoom ke bahu unit, reticle muncul, info "Estimasi kena ~X%" |
| Drag layar | Reticle bergeser, estimasi berubah |
| TEMBAK / Space | 3 tracer, AP berkurang 2, console `kena 30 damage` |
| BATAL / Escape | Kembali ke kamera taktis, AP tidak berkurang |

Catatan Android: estimasi hit memakai 48 raycast **hanya saat bidikan berubah**, bukan tiap frame.
Peluru memakai raycast per langkah (lebih murah dari Rigidbody + continuous collision di mobile).

---

# Tahap 5: Limb System (Bagian Tubuh)

Setup otomatis: `Scripts/Editor/Stage5SceneSetup.cs` (jalan sekali bila `BP_Humanoid.asset` belum ada,
atau **Tools > Turn Based Tactics > Setup Tahap 5 (Limb System)**, aman diulang). Yang dibuat:
- `BodyPlanDefinition` `BP_Humanoid` (Kepala 30 HP x1.5 dmg, Badan 60, Tangan Kiri/Kanan 40, Kaki 50), dipasang ke UD_Assault & UD_Crabman
- Tiap unit: CapsuleCollider dihapus & capsule disembunyikan, diganti child `Body` berisi 5 primitive
  (Sphere kepala, Cube badan/tangan/kaki) di layer `Unit`, masing-masing dengan `BodyPart`
- `UnitLimbs` di root tiap unit

| Script | Fungsi |
|---|---|
| `BodyPartType` | Enum Kepala/Badan/Tangan Kiri/Tangan Kanan/Kaki + nama tampilan |
| `BodyPlanDefinition` | SO: HP & pengali damage per bagian + besar debuff |
| `BodyPart` | Hitbox (`IDamageable`), meneruskan damage + tipe bagian ke `UnitLimbs`; warna gelap saat hancur (MaterialPropertyBlock) |
| `UnitLimbs` | HP per bagian, status hancur, debuff, event `OnAnyLimbDamaged` / `OnAnyLimbDisabled` |
| `WeaponDefinition.RequiresBothArms` | Senjata berat: tidak bisa dipakai bila satu tangan hancur |

Debuff saat hancur: Kaki = biaya AP gerak x2, Tangan = spread x1.5 per tangan (dua tangan = tidak bisa menembak),
Kepala = spread x1.25, Badan = pendarahan 10 HP tiap awal giliran. Damage ke bagian tubuh juga mengurangi HP total.

## Tes
| Cek | Hasil |
|---|---|
| Bidik musuh | Panel kanan: HP tiap bagian tubuh. Baris 2: estimasi kena per bagian (Kepala x%, Badan y%...) |
| TEMBAK | Console `[Limb] ... Tangan Kiri kena 30` lalu `[Unit] ... kena 30 damage` |
| Cheat Editor 1-5 | 25 damage ke Kepala/Badan/Tangan Ki/Tangan Ka/Kaki unit terpilih |
| Kaki hancur | Jangkauan gerak menyusut; (2,0)→(5,1) jadi 3 AP (normal 2 AP) |
| Dua tangan hancur | Tap musuh → HUD "Tidak bisa: Kedua tangan hancur" |
| Badan hancur + END TURN | `berdarah (badan hancur): -10 HP` |
| Unit terpilih mati | Seleksi otomatis pindah ke unit pemain lain |

Catatan Android: hitbox memakai primitive collider (Sphere/Box), jauh lebih murah dari MeshCollider.
Pencarian BodyPart saat estimasi memakai array 5 collider (tanpa GetComponent per raycast); teks UI dibangun
ulang hanya saat bidikan/HP berubah.

---

# Tahap 6: Giliran Musuh (AI) & Overwatch

Setup otomatis: `Scripts/Editor/Stage6SceneSetup.cs` (jalan sekali bila penanda `Scenes/.stage6_done` belum ada,
atau **Tools > Turn Based Tactics > Setup Tahap 6 (AI Musuh & Overwatch)**, aman diulang). Yang dibuat:
- `OverwatchSystem` (Projectile Mask = Ground | Obstacle | Unit, jangkauan 8 tile)
- `EnemyAI` (Camera Controller, Projectile Mask, bobot skor tile di Inspector)

| Script | Fungsi |
|---|---|
| `TurnSystem` | Dua fase: Pemain → END TURN → Musuh (AP musuh diisi, AI jalan) → giliran baru. Event `OnPhaseChanged`, `OnBattleEnded` (menang/kalah) |
| `ITurnPhaseRunner` | Interface fase; AI mendaftar ke TurnSystem tanpa TurnSystem tahu kelas AI |
| `BurstFire` | Matematika spread + penembakan burst yang dipakai bersama pemain, AI, dan Overwatch |
| `EnemyAI` | Utility AI: nilai tiap tile (LoS ke target, cover, risiko terekspos, jarak ideal, biaya AP), jalan, tembak; tanpa target → Overwatch. Penilaian dicicil 12 tile/frame |
| `OverwatchSystem` | Siaga (habiskan sisa AP); saat lawan tiba di tile dalam jangkauan + LoS: gerak di-pause, tembak 1 burst, lanjut bila masih hidup |
| `Unit` | Event `OnAnyUnitTileReached`, `PauseMovement/ResumeMovement`, `IsOnOverwatch` (label `[OW]`), mati saat berjalan tetap memanggil callback |

## Tes
| Cek | Hasil |
|---|---|
| OVERWATCH / tombol O | AP jadi 0, label `[OW]`, lingkaran biru jangkauan |
| END TURN / Enter | Banner "FASE MUSUH...", kamera mengikuti musuh, musuh bergerak lalu menembak, lalu Giliran 2 |
| Musuh lewat zona siaga pemain | `[Overwatch] ... bereaksi menembak` di tengah jalan |
| Musuh tanpa target | Masuk Overwatch (lingkaran merah); pemain yang lewat ditembak |
| Semua unit pemain mati | Banner KALAH (semua musuh mati = MENANG) |

Tuning di Inspector `EnemyAI`: `Aim Spread Multiplier` (1.5 = AI sedikit kurang akurat dari pemain), bobot cover/LoS.

---

# Tahap 7: UI Mobile (uGUI)

**Package:** `com.unity.ugui` 2.6.0 (Window > Package Manager > + > Install package by name). Teks memakai
`UnityEngine.UI.Text` + font bawaan `LegacyRuntime.ttf` (tanpa dialog import TMP Essentials).

Setup otomatis: `Scripts/Editor/Stage7SceneSetup.cs` (sekali bila `Scenes/.stage7_done` belum ada, atau
**Tools > Turn Based Tactics > Setup Tahap 7 (UI Mobile)**, aman diulang). Yang dibuat di scene:
- `EventSystem` + `StandaloneInputModule` (jalan dengan Input Manager lama, termasuk touch Android)
- Canvas `BattleHUD`: Screen Space Overlay, `CanvasScaler` Scale With Screen Size 1920x1080 match 0.5, `GraphicRaycaster`, `BattleHud`
- Child `SafeArea` (`SafeAreaFitter`) → semua panel di dalamnya, aman dari notch/punch-hole
- HUD IMGUI lama dimatikan (`DebugTurnHud.drawGui` / `FreeAimController.drawDebugGui` = false); shortcut keyboard & cheat tetap aktif

| Elemen | Posisi | Isi |
|---|---|---|
| TurnText / PhaseBanner | Atas | "GILIRAN n", banner merah "FASE MUSUH" |
| Toast | Atas tengah | Aksi ditolak, reaksi overwatch, unit tewas, giliran baru (pudar otomatis, tidak memblokir tap) |
| UnitPanel | Kiri bawah | Nama, HP bar (warna gradient), 4 pip AP, 5 bar anggota tubuh, status luka |
| ActionBar | Kanan bawah (zona jempol) | UNIT BERIKUT · OVERWATCH (jadi "SIAGA" saat aktif) · END TURN, 230x150 |
| AimPanel | Saat membidik | Info senjata + estimasi per bagian, panel HP target, TEMBAK (kanan bawah) / BATAL (kiri bawah) |
| EndPanel | Layar penuh | MENANG!/KALAH! + MAIN LAGI (reload scene) |

| Script | Fungsi |
|---|---|
| `BattleHud` | View murni: subscribe event TurnSystem/UnitActionSystem/Unit/FreeAim/Overwatch, update teks hanya saat event (bukan tiap frame) |
| `UIBar` | Bar isi via `anchorMax.x` (tanpa Image.fillAmount / sprite khusus), warna dari Gradient |
| `SafeAreaFitter` | Anchor = `Screen.safeArea`, hitung ulang hanya saat safe area/resolusi berubah |
| `ScreenInputBlocker` | Tambah `IsOverUI`: `EventSystem.RaycastAll` dengan PointerEventData & list yang dipakai ulang (0 alokasi per tap) |
| `TacticalInputReader` | Sentuhan yang DIMULAI di atas tombol tidak dipakai untuk tap grid / pan kamera sampai jari diangkat |
| `UnitActionSystem` | `SelectNextUnit()`; tap di **badan** unit (raycast layer Unit) dihitung sebagai tap di tile unit itu |

## Tes (Editor, 2560x1440)
| Cek | Hasil |
|---|---|
| UNIT BERIKUT | Pindah Assault_B → Assault_A, tap tidak tembus ke grid |
| Tap tile 2x | "Gerak: 1 AP - tap lagi untuk konfirmasi", pip AP 4 → 3 |
| Tap badan musuh | Mode bidik: panel info, panel HP target, TEMBAK 2 AP / BATAL |
| TEMBAK | Peluru keluar, pip AP 3 → 1, tombol OVERWATCH redup (AP kurang) |
| END TURN | Banner FASE MUSUH, tombol non-aktif, lalu GILIRAN 2 |
| Unit terluka | HP bar merah 15/120, bar Badan/Tgn Ki kuning/oranye, "Luka: X Kpl" |
| OVERWATCH | Tombol jadi SIAGA, nama "[SIAGA]", pip AP kosong |
| Semua unit mati | Toast "... tewas", panel KALAH!, MAIN LAGI me-reload scene |

Catatan Android: satu Canvas statis (tidak ada layout group/ContentSizeFitter yang rebuild tiap frame); Text diberi
`raycastTarget = false` supaya GraphicRaycaster hanya mengecek tombol/panel; toast memakai `CanvasGroup.alpha`
(tidak `SetActive`, jadi tidak memicu rebuild canvas penuh). Ukuran tombol ≥ 150 px referensi ≈ 9-10 mm di HP 6".

---

# Tahap 8: Balancing Musuh

## Kenapa pemain selalu kalah (sebelum)
- Musuh memakai Assault Rifle yang sama (3x30) dan membidik **tepat** di tengah badan; spread x1.5 saja masih ~59% kena per peluru di 14 m.
- Kedua musuh menembak target yang sama (fokus tembak): 2 burst ≈ 106 damage vs HP 120.
- Pemain mulai di tempat terbuka, musuh di belakang cover; Overwatch musuh seakurat bidikan pemain.

## Perubahan
| Asset / Script | Nilai |
|---|---|
| `AIDifficultyDefinition` (SO baru) `AID_Normal` | Spread x1.5, **aim error 0.45 m** (titik bidik digeser acak), Overwatch musuh spread x1.75, penalti fokus tembak 50% |
| `WD_CrabmanGun` (senjata musuh baru) | 3 peluru x **20** dmg, spread 3°, 2 AP (Assault Rifle pemain tetap 3x30, 2.5°) |
| `EnemyAI` | Pakai profil kesulitan, sebar target, faksi bisa diganti (`controlsEnemies`) untuk simulasi; berhenti menembak bila pertempuran sudah selesai |
| `OverwatchSystem` | Reaksi musuh memakai `enemyDifficulty` (aim error + spread x1.75) |
| Scene | Assault_A mulai di (1,2) di belakang Half Cover (1,3); Assault_B di (3,2) di belakang Obstacle (3,3) |

Menu: **Tools > Turn Based Tactics > Terapkan Balancing Tahap 8** (aman diulang). Semua angka bisa diubah di Inspector asset
`ScriptableObjects/AI/AID_Normal` dan `ScriptableObjects/Weapons/WD_CrabmanGun`; buat `AID_Mudah`/`AID_Sulit` untuk tingkat kesulitan lain.

## Simulator balancing (`AutoBattleSimulator`)
**Tools > Turn Based Tactics > Simulasi Balancing (20 pertempuran)**: Play mode otomatis, sisi pemain dikendalikan AI yang sama
dengan profil `AID_PlayerSim` (spread asli, aim error 0.2 m, fokus tembak), Time.timeScale 6, scene di-reload tiap pertempuran,
ringkasan di Console (`[Sim] SELESAI ...`). Semua sistem asli (proyektil, cover, limb, Overwatch). Di Play biasa komponen ini mati sendiri.

| | Menang | Kalah | Rata-rata giliran | Unit pemain hidup | Musuh hidup |
|---|---|---|---|---|---|
| Sebelum | 2/20 (10%) | 18/20 (90%) | 3.4 | 0.15 / 2 | 1.00 / 2 |
| Sesudah | 13/20 (65%) | 7/20 (35%) | 4.7 | 1.15 / 2 | 0.35 / 2 |

Target "Normal" ±65-75% untuk pemain AI sederhana; pemain manusia (bisa memilih posisi & bagian tubuh) seharusnya lebih tinggi.
Akurasi AI via aim error dipilih daripada menurunkan HP/damage saja: trade-off murah di Android (1x `Random.insideUnitCircle` per
tembakan, 0 alokasi) dan tetap balistik nyata, jadi cover tetap bermakna.

---

# Tahap 9: Item & Granat

Setup otomatis: `Scripts/Editor/Stage9ItemSetup.cs` (sekali bila `Scenes/.stage9_done` belum ada, atau
**Tools > Turn Based Tactics > Setup Tahap 9 (Item & Granat)**, aman diulang). Yang dibuat:
- `ScriptableObjects/Items/ID_FragGrenade` (Granat Frag) & `ID_Medkit`
- `UD_Assault`: 1 granat + 1 medkit; `UD_Crabman`: 1 granat + 1 medkit (Inspector > Starting Items)
- GameObject `ItemActionSystem`; HUD dibangun ulang dengan 2 tombol item (di atas tombol aksi) + panel sasaran

| Script | Fungsi |
|---|---|
| `ItemDefinition` (SO abstrak) | Nama, label tombol, AP, jangkauan, butuh tangan utuh, jenis sasaran |
| `GrenadeDefinition` | 40 dmg di pusat → 50% di tepi radius 3 m, 35% damage ke SEMUA bagian tubuh, obstacle di antara = x0.25, lintasan parabola |
| `MedkitDefinition` | +40 HP, +25 HP tiap bagian tubuh, bagian hancur pulih (debuff hilang); diri sendiri / tile sebelah |
| `UnitInventory` | Class C# milik `Unit` (bukan komponen); charges per pertempuran, event `OnAnyInventoryChanged` |
| `ItemActionSystem` | Mode sasaran pemain (tap → preview, tap lagi / LEMPAR → pakai), `SimulateGrenade` (lintasan & korban, sama persis dengan eksekusi), `Use()` coroutine untuk pemain & AI |
| `UnitLimbs` | `ApplyBlastDamage` (ledakan kena semua bagian), `HealAll` |
| `Unit` | `Heal`, `Inventory`, event `OnAnyUnitHealed` |
| `EnemyAI` | Medkit bila HP < 50%; granat bila kena ≥ 2 lawan atau nilainya > perkiraan damage tembakan (luka kawan x2) |
| `BattleHud` | Tombol "GRANAT x1 / 2 AP", panel sasaran (teks preview, LEMPAR/PAKAI, BATAL), toast hasil |

Matematika: lintasan `P(t) = lerp(A, B, t) + up * h * 4t(1-t)`, h = 2 m + 0.3 x jarak. Lintasan dicek per segmen
(24 Linecast); menabrak obstacle → meledak di titik tabrak (garis preview jadi merah, teks "MENABRAK obstacle!").

## Tes
| Cek | Hasil |
|---|---|
| Tombol GRANAT | Tile dalam 6 tile disorot, teks "tap tile sasaran" |
| Tap (5,7) | Lintasan kuning, tile ledakan oranye, "Crabman_2 -26" (kena tepi + cover) |
| LEMPAR | Granat terbang, Crabman_2 100 → 74 HP, toast, tombol jadi GRANAT x0/x1, AP 4 → 2 |
| MEDKIT (kaki hancur, 70 HP) | Preview "+40 HP, pulihkan Kaki", PAKAI → 110/120, bar Kaki kembali kuning, MEDKIT x0 |

## Simulasi (20 pertempuran AI-vs-AI)
| Konfigurasi | Menang | Rata-rata giliran | Pemain hidup |
|---|---|---|---|
| Tanpa item (Tahap 8) | 65% | 4.7 | 1.15 / 2 |
| Pemain 2 granat (50 dmg) + medkit, musuh 1 granat | 100% | 2.7 | 1.95 / 2 |
| Pemain 1 granat (40 dmg) + medkit, musuh 1 granat | 100% | 3.5 | 2.00 / 2 |
| **Kedua pihak 1 granat (40) + 1 medkit (dipakai)** | **85%** | 4.2 | 1.70 / 2 |

Catatan Android: preview dihitung hanya saat tile sasaran berubah; LineRenderer, bola granat & ledakan dibuat sekali lalu
dipakai ulang; ledakan memeriksa `Unit.AllUnits` (beberapa unit) alih-alih `OverlapSphere` sehingga tanpa alokasi.

# Tahap 10: Kelas Unit & Skill Tree

## Arsitektur (folder `Scripts/Abilities`)

| Bagian | Isi |
|---|---|
| `UnitClassDefinition` (SO, `UC_*`) | Identitas kelas, warna, `ArmorProfile` per bagian tubuh, `skillTree[]` (skill + level syarat + prasyarat). |
| `AbilityDefinition` → `ActiveAbilityDefinition` / `PassiveAbilityDefinition` (SO, `AB_*` / `PA_*`) | Skill aktif: biaya AP, cooldown, targeting (Self/Tile/EnemyUnit/AllyUnit), jangkauan, area, LoS, `Execute()` coroutine, `EvaluateForAI()`. Pasif: hook virtual (spread, biaya AP, damage keluar/masuk, aura armor, blok mental, dsb.). |
| 6 tipe skill aktif generik | `MoveAbility` (Dash, Jet Jump), `SelfBuffAbility` (Quick Aim, Rapid Clearance, Adrenaline, Armor Break, Vanish, Hazard Immunity), `TargetUnitAbility` (Marked, Mind Control, Field Repair), `AreaAbility` (War Cry, Barrage, Cluster Bomb, Shredder, Mind Crush), `MeleeAbility` (Bash, Shield Bash), `DeployAbility` (Auto-Turret, Decoy, Bulwark). |
| `StatusEffectDefinition` (SO, `SE_*`) | Data murni: DoT + tipe damage, shred armor, penalti AP, pengali damage/spread/gerak, stealth, mind control, blok serangan, kekebalan, rantai status (Burn → 30% Panic, Adrenaline → Lemas). |
| `UnitAbilities` (komponen per unit) | Slot skill aktif (cooldown, pemakaian), pasif, status aktif, semua query modifier. |
| `DamageInfo` + `DamageResolver` | Satu pipeline untuk peluru, granat, skill, DoT: kekebalan → pengali penyerang/target → Armor Break → armor bagian tubuh + aura. |
| `AbilitySystem` (IPhaseStartHandler) | Awal fase: tick status, hazard api/asam, lepas Bulwark, turret menembak. |
| `CombatReactions` | Antrean reaksi (Return Fire) diproses setelah burst selesai, jadi tembakan tidak tumpang tindih. |
| `SquadSpawner` + `UnitFactory` | Squad acak tiap pertempuran: pemain 4 kelas berbeda, musuh 2 Crabman + 2 kelas acak. |

Mind Control membalik faksi unit (`SetFactionFlipped`) sampai awal giliran pengendali berikutnya. Menang/kalah tetap dihitung dari faksi asli dan tidak menghitung turret/decoy.

## UI skill (zona jempol kanan)
`AbilityBarView` dibangun saat runtime di atas bar item: tombol di-pool (maks 6), warna = warna skill, baris 2 = biaya AP atau sisa cooldown, abu-abu bila tidak bisa dipakai, ScrollRect horizontal + `RectMask2D` bila skill lebih banyak dari lebar bar. Baris kecil di atasnya menampilkan kelas + nama pasif.
Alur: tombol skill → tile valid disorot ungu → tap sasaran (area efek disorot + teks preview) → tap lagi atau **PAKAI** (kanan bawah). **BATAL** di kiri bawah, sama dengan mode item & bidik.

Trade-off Android: `RectMask2D` (clip di CPU, tanpa stencil) dipilih daripada `Mask`; tombol tidak dibuat ulang saat ganti unit, hanya diisi ulang lewat event.

## Setup
Otomatis sekali, atau **Tools > Turn Based Tactics > Setup Tahap 10 (Kelas & Skill)**. Membuat 16 `SE_*`, 30 `AB_*`/`PA_*`, 10 `UC_*`, senjata kelas, 10 `UD_*` + `UD_AutoTurret`/`UD_Decoy`, lalu memasang AbilitySystem, HazardSystem, CombatVfx, AbilityActionSystem, SquadSpawner, dan AbilityBarView. Unit lama di scene dihapus.

## Simulasi
**Tools > Turn Based Tactics > Simulasi Kelas Acak (30 pertempuran)**. Hasil di Console (`[Sim] SELESAI`) dan di file `Logs/SimReport.txt`: win rate, komposisi squad tiap pertempuran, jumlah error, dan berapa kali tiap skill/pasif/status terpakai.

## Hasil simulasi (squad acak, AI-vs-AI)
| Komposisi musuh (vs 4 kelas pemain, 1 granat + 1 medkit) | N | Menang |
|---|---|---|
| 2 Crabman + 2 kelas (semua granat+medkit) | 60 | 82% (73% & 90%) |
| 3 Crabman granat+medkit + 2 kelas | 40 | 63% |
| 3 Crabman granat saja + 2 kelas | 40 | 80% |
| 3 Crabman medkit saja + 2 kelas | 40 | 88% |
| **3 Crabman granat+medkit + 2 kelas tanpa granat (final)** | 40 | **75%** (30 M / 9 K / 1 seri), rata-rata 5.3 giliran |

Semua putaran: **0 error/exception**. Ke-20 skill aktif dan ke-10 pasif terpakai (laporan lengkap: `Docs/sim/Tahap10-SimReport.txt`).
Knob balancing ada di `SquadSpawner` (jumlah Crabman, `enemyClassRemovedItem`) dan inventori `UD_Crabman`.

# Tahap 11 (bagian 1): Geoscape & Transisi Data Antar-Scene

## Arsitektur data (folder `Scripts/Strategy`)
| Lapisan | Isi | Kenapa |
|---|---|---|
| `Data/` | `GameSessionData` (seluruh kampanye), `SoldierRecord` (HP, HP 5 limb, XP, level, jam rawat), `WorldNodeState`, `MissionRequest`/`MissionResult`, `ResourceWallet` | Plain class `[Serializable]` + `List` → langsung `JsonUtility`. State runtime **bukan** ScriptableObject (SO yang diubah saat Play ikut tersimpan ke asset di Editor dan tidak bisa ditulis di build). |
| `Core/` | `SaveSystem` (JSON di `persistentDataPath`, tulis `.tmp` lalu `File.Replace` + `.bak`), `GameSession` (pemegang static lintas scene), `GeoscapeConfig` & `UnitRegistry` (ScriptableObject data desain), `NewGameFactory`, `GeoscapeRules` (simulasi waktu murni C#), `MissionResolver` | Logika tanpa MonoBehaviour → bisa diuji & tidak bergantung frame. Data desain tetap SO (diubah di Inspector). |
| `Geoscape/` | `GeoscapeManager`, `GeoscapeCamera`, `GeoscapeHud`, `WorldNodeView`, `DropshipView`, `GeoscapeVisuals` | View/HUD hanya mendengar event manager/aturan. |
| `Battle/` | `MissionBridge` | Sisi scene Battle: squad roster masuk, hasil misi keluar. |

**Alur transisi:** Geoscape → `pendingMission` disimpan ke JSON **sebelum** `LoadScene` → Battle (`MissionBridge` memasang `SquadSpawner.Provider`; unit dibuat dengan HP & HP limb tersimpan sebelum `Start`) → pertempuran selesai → `MissionResult` (HP, limb, kill per prajurit) disimpan → tombol **KE PETA** → `GeoscapeManager` menerapkan hasil sekali (hadiah, XP/level, jam rawat, gugur 65% / luka parah 35%, Haven aman / Nest hancur) lalu menyimpan.
Kenapa static + JSON, bukan `DontDestroyOnLoad`: Android bisa membunuh proses kapan saja; karena state selalu ada di disk sebelum pindah scene, kampanye bisa dilanjutkan (misi yang terputus dibatalkan, squad pulang).

## World Map
- Node acak per kampanye: Markas, 5 Haven, 3 situs jarahan, 2 Sarang. Tap node → panel info bawah + tombol aksi besar di kanan bawah (**KIRIM DROPSHIP** / **LUNCURKAN MISI**).
- Waktu **II / 1x / 2x** (1x = 1,5 jam dunia/detik, 2x = x3). Langkah simulasi dipecah ≤ 1 jam supaya lag tidak melompati event. Peluang serangan per jam dihitung `1 - (1 - p)^jam` (tidak tergantung frame rate).
- **Mist** tumbuh dari tiap Sarang; Haven di dalam Mist berpeluang diserang → **timer darurat 36 jam** (daftar merah kiri atas, tap = kamera ke lokasi, waktu auto-pause). Tidak ditolong → Haven jatuh, evolusi alien naik.
- Misi: Haven diserang = *Haven Defense*, situs jarahan = *Scavenge & Extract* (atau *Elimination* bila sudah tertelan Mist), Sarang = *Nest Assault*. Jumlah musuh per tipe misi + kelas tambahan per 2 level evolusi (maks 7 musuh di peta 10x10).
- Ekonomi harian: Material/Tech dari markas, Food dari tiap Haven, Food dimakan prajurit. Prajurit luka pulih otomatis seiring waktu.
- Auto-save: tiap ganti hari, saat Pause, saat app ke background (`OnApplicationPause`), dan sebelum pindah scene.

## Setup & cara main
Otomatis sekali, atau **Tools > Turn Based Tactics > Setup Tahap 11 (Geoscape)**: membuat `ScriptableObjects/Strategy/UnitRegistry` + `GeoscapeConfig`, memasang `MissionBridge` di `Battle_Test`, membuat `Scenes/Geoscape.unity`, dan Build Settings = Geoscape (scene awal) + Battle_Test.
- **Mainkan Kampanye (Geoscape)**: buka scene Geoscape lalu Play. **Hapus Save Kampanye**: mulai dari nol (atau tombol **BARU** 2x tap di HUD).
- Uji cepat (Editor/development build): tombol **DEBUG SERANG** di peta; **F9** di pertempuran misi = sisi pemain dimainkan AI.
- Play `Battle_Test` langsung tanpa misi pending = squad acak Tahap 10 seperti biasa (simulasi balancing tidak terpengaruh).

## Hasil play-test (Editor)
Peta → serangan (DEBUG) → dropship 5 jam → Haven Defense dengan 4 prajurit roster → menang giliran 5 (3/4 selamat, 4 kill) → kembali ke peta: hadiah 40M/10T/80F, 2 prajurit dirawat 23 & 39 jam, 1 gugur → pulih otomatis hari 2–3 → serangan alami hari 4 di Haven dalam Mist → dibiarkan → Haven jatuh hari 5, evolusi Lv 1. Save dimuat ulang benar setelah Stop/Play. **0 error, 0 warning.**

## Bagian 2: Markas, Riset, Rekrut, Mundur
- `FacilityDefinition` / `ResearchDefinition` (ScriptableObject) berisi daftar `StrategyEffect` (+pulih, +Material/Tech/Food harian, +kecepatan riset, +ukuran squad, +kapasitas barak, +kecepatan dropship, +granat/medkit per prajurit, +jam darurat, +hadiah misi). `StrategyModifiers` menjumlah semua efek sekali saat bangunan/riset selesai, jadi konten baru cukup asset baru.
- `BaseManager` (satu proyek bangunan sekaligus, 6 fasilitas: Klinik, Bengkel, Laboratorium, Kebun Hidroponik, Barak, Hangar), `ResearchSystem` (satu riset aktif, 7 riset, ada prasyarat), `RosterManager` (rekrut kelas acak, dibatasi kapasitas barak).
- HUD: tombol **MARKAS** (bangun + rekrut) dan **RISET**. Selesai bangun/riset → pause + pemberitahuan.
- Pertempuran misi: tombol **MUNDUR** (kanan atas, tap 2x) → misi gagal tanpa korban tambahan, Haven tetap diserang (timer jalan terus).
- Setup aset: **Tools > Turn Based Tactics > Setup Tahap 11b (Markas & Riset)** (otomatis sekali).
- Play-test: rekrut (roster 8/10), bangun Laboratorium, riset Medkit Lapangan selesai → di misi berikutnya tiap prajurit membawa MEDKIT x2; MUNDUR → kembali ke peta, Haven masih diserang. 0 error.

---

# Tahap 12 — AlienEvolutionManager (Alien Beradaptasi)

## Cara kerja
- `MissionBridge` merekam taktik pemain selama misi: rasio headshot (event `UnitLimbs.OnAnyPartHit`), jarak tembak (≥ 11 m = jauh), dan damage Explosive/Fire (`OnAnyUnitDamaged`). Hasilnya dikirim lewat `MissionResult.tactics`.
- `AlienEvolutionManager` (plain C#) menyimpan profil taktik dengan EMA α = 0.4 (misi pertama = baseline), lalu menghitung *pressure* per taktik terhadap ambang (headshot 0.2, jauh 0.55, dekat 0.55, ledakan 0.15, api 0.08).
- Setiap kali level evolusi naik, `GeoscapeRules` memanggil `ChooseMutation()`: mutasi yang meng-counter taktik paling dominan dan belum dimiliki → disimpan di `GameSessionData.alienMutations`.
- Misi berikutnya membawa daftar mutasi (`MissionRequest.mutations`); `MissionBridge` menambahkan `MutationPassive` ke Crabman (armor per limb, resist tipe damage, status on-hit, biaya gerak) + marker visual kecil tanpa collider.

## Mutasi bawaan (`ScriptableObjects/Strategy/Mutations`)
| Asset | Counter | Efek |
|---|---|---|
| MU_HeadCarapace | Headshot | +armor kepala |
| MU_AcidSpitter | Jarak jauh | serangan 50% memberi SE_Acid |
| MU_LeapLegs | Jarak dekat | biaya gerak ×0.65 |
| MU_BlastPlating | Ledakan | damage ledakan ×0.5, +3 armor |
| MU_FireGland | Api | damage api ×0.3 |

## Setup & tes
- Menu **Tools › Turn Based Tactics › Setup Tahap 12 (Evolusi Alien)** — membuat aset mutasi, memasukkan ke StrategyCatalog, dan menyetel GeoscapeConfig (peluang serangan Mist 0.012/jam, maxEnemies 6).
- Menu **Uji Evolusi Alien** — 5 profil taktik sintetis → `Logs/EvolutionTest.txt` (hasil: 5/5 mutasi tepat).
- HUD Geoscape: baris tanggal menampilkan "· mutasi N"; panel Riset punya baris INTEL ALIEN.
- Trade-off Android: pelacakan taktik hanya lewat event (tanpa polling di Update), mutasi = data SO sehingga menambah mutasi baru cukup membuat aset baru.

---

# Tahap 13 — Dual-Class & Perk Personal

## Cara kerja
- **Perk personal**: tiap rekrut mendapat 2–3 `PerkPassive` acak berbobot (`SoldierProgression.RollPerks`), tanpa duplikat dan tanpa dua perk satu grup eksklusif. Save lama otomatis dimigrasi saat Geoscape dibuka.
- **Dual-class**: saat prajurit mencapai **Lv4** (`GeoscapeConfig.dualClassLevel`), tanda ★ muncul di SQUAD. Tombol **LATIH** → pilih prajurit → pilih 1 dari 9 kelas lain. Skill kelas kedua terbuka bertahap: Lv4 = aktif 1, Lv5 = aktif 2, Lv6 = pasif.
- Skill kelas utama kini mengikuti level prajurit (minimal level bawaan UnitDefinition = 3, jadi rekrut baru tidak lebih lemah).
- Di misi, `MissionBridge` memanggil `UnitAbilities.ApplyProgression(level, kelasKedua, levelKelasKedua)` lalu `AddPassive` untuk tiap perk, sebelum `Start()` unit. Log Console menampilkan "Citra(Vanguard/Ordnance Lv6 skill 4 perk Nekat, Quarterback)".

## Perk bawaan (`ScriptableObjects/Strategy/Perks`)
| Asset | Nama | Efek | Grup |
|---|---|---|---|
| PK_Quarterback | Quarterback | +1 granat | – |
| PK_Cautious | Hati-hati | damage diterima ×0.85, diberikan ×0.9 | 1 |
| PK_Reckless | Nekat | damage diberikan ×1.2, diterima ×1.15 | 1 |
| PK_EagleEye | Mata Elang | spread ×0.85 | 2 |
| PK_Steady | Tenang | spread ×0.7 bila belum bergerak | 2 |
| PK_Sprinter | Pelari | biaya gerak ×0.85 | – |
| PK_Brute | Kekar | +2 armor semua bagian | – |
| PK_FieldMedic | Paramedis | +1 medkit | – |

## Setup & tes
- Menu **Setup Tahap 13 (Dual-Class Perk)** — membuat aset perk, mengisi StrategyCatalog.perks, set dualClassLevel 4, perk 2–3.
- Menu **Uji Perk & Dual-Class** — 500 rekrut acak + aturan dual-class → `Logs/ProgressionTest.txt` (LULUS: 256 rekrut 2 perk, 244 rekrut 3 perk, 0 konflik).
- Panel LATIH punya baris "DEBUG: +100 XP semua prajurit" (Editor/DEBUG saja) untuk menguji cepat.
- Play-test: Citra Vanguard/Ordnance Lv6 → skill bar DASH, RAPID CLEAR, CLUSTER, SHRED + granat x3 (bawaan + Quarterback + Extra Pockets); misi menang, 0 error.
- Trade-off Android: perk = pasif biasa (hook aritmetika murah, tanpa Update), daftar skill dibangun sekali saat spawn.

---

# Tahap 14 — Game Feel, Barel Peledak, Cover Hancur, Uji Performa

## Komponen (Scene Battle_Test, dibuat oleh menu **Setup Tahap 14 (Game Feel)**)
- **GameFeel** (`Feedback/`): `GameFeelDirector` hanya mendengar event statis gameplay (Unit damage/heal/mati, limb hancur, armor terkikis, damage ditahan, headshot, ledakan, cover rusak) → screen shake, hit-stop, angka melayang. Semua angka di `ScriptableObjects/Feedback/GameFeelConfig.asset`.
  - Screen shake: `CameraController.AddShake(amplitudo, durasi)`, Perlin noise yang meluruh kuadratik, dipasang setelah pose kamera (tidak membuat kamera melenceng). `CameraController.ShakeEnabled` untuk opsi aksesibilitas.
  - Hit-stop (headshot, limb hancur, kill): timeScale × 0.05 selama 0.08 s waktu nyata, cooldown 0.25 s, kembali ke skala SEBELUMNYA (cocok dengan mode 2x nanti).
  - `FloatingTextPool`: 24 TextMesh dibuat sekali, string angka di-cache 0–299 → nol alokasi per hit. Warna: merah HP, kuning "-N ARMOR", magenta "BADAN HANCUR!", abu "DITAHAN", hijau "+N", krem damage cover.
- **Cover hancur** (`WorldObjects/DestructibleCover`): semua obstacle ber-CoverObject. Full 100 HP → runtuh jadi Half (tinggi separuh) → Half 50 HP → hilang. Peluru ×0.5, ledakan penuh. Grid dipindai ulang hanya saat bentuk berubah.
- **Barel peledak** (`WorldObjects/ExplosiveBarrel`): 3 barel merah (Half cover, 15 HP) di baris tengah. Bisa ditembak; meledak 35 dmg radius 3.2 m (falloff + pengurangan di balik cover), merusak lingkungan (berantai ke barel lain/cover), dan menyalakan api 2 ronde. Pelaku tembakan tercatat sebagai penyerang.
- Granat & skill area ledakan kini juga memicu barel/cover lewat `Explosion.DamageEnvironment` + shake lewat `Explosion.Notify`.

## Uji performa 8 vs 12
- Menu **Uji Performa 8 vs 12**: 8 prajurit (AI) vs 6 Crabman + 6 kelas, timeScale 2, hasil di `Logs/PerfTest.txt`.
- Hasil Editor (PC, log dimatikan selama uji): rata **2.04 ms (≈489 fps)**, p95 2.27 ms, maks 31.9 ms (spike saat AI menghitung giliran 12 unit); 4 giliran, pemain menang. Run pertama (log aktif): rata 2.44 ms, 2 barel meledak, 3 cover runtuh, 5 cover hancur, 0 error.
- GC terukur ±9.4 KB/frame di Editor. Angka ini termasuk overhead Editor (Inspector/Game view) sehingga belum bisa diatribusikan ke kode game; perlu dicek dengan Profiler di build Android (Development Build + Autoconnect Profiler). Spike maks ±30 ms berasal dari perencanaan AI; kandidat optimasi: sebar evaluasi AI per frame (coroutine time-slicing).

---

# Tahap 15 — QoL Mobile: Hint Tembak, Undo Gerak, Speed 1x/2x, Auto-Save

## Setup
- Menu **Setup Tahap 15 (QoL Mobile)** (juga jalan otomatis sekali, marker `Scenes/.stage15_done`): mengisi `UnitRegistry.statusEffects` (dipakai saat load status) dan menambah komponen `BattleQoLHud` ke objek **BattleHUD**. Tidak ada setup Inspector manual.

## Fitur
- **Konfirmasi 2 langkah + hint tembak**: tap tile = preview (jalur + garis LoS dari tujuan), tap lagi = jalan. `CombatPreviewVisual.onlyShootableTargets` kini hanya menggambar garis ke musuh yang terlihat DAN dalam `MaxRange` senjata; event statis `OnShootableCountChanged(int, bool)` dipakai `BattleQoLHud` untuk label "Dari tujuan: N musuh bisa ditembak" (merah bila 0).
- **UNDO GERAK** (kiri bawah): muncul setelah unit bergerak. Mengembalikan posisi + AP. Dibatalkan otomatis bila: ada aksi lain (SetBusy), overwatch terpicu, ada damage, fase berganti, atau gerakan itu **memperlihatkan musuh baru** (tidak boleh "mengintip gratis"). Log: "Musuh baru terlihat ... undo tidak tersedia".
- **SPEED 1x/2x** (kiri atas): `Core/BattleSpeed` (static, disimpan di PlayerPrefs) mengatur `Time.timeScale`; hit-stop Tahap 14 kembali ke skala ini. Autopilot F9 / simulasi memakai `BattleSpeed.ExternalControl` agar tidak saling timpa.
- **Auto-save JSON**: `Persistence/BattleSaveSystem` menulis `persistentDataPath/battle_autosave.json` (tulis `.tmp` lalu replace, atomik) di awal giliran 1 dan setiap awal giliran pemain. Isi: giliran, unit (definisi, posisi, HP, HP limb, armor, item, cooldown, status, kill), cover/barel yang rusak, prajurit yang sudah tumbang, dan statistik taktik misi.
- **Lanjutkan misi**: bila game ditutup di tengah misi, membuka Geoscape langsung memuat Battle lagi; `MissionBridge` men-spawn unit dari save (seed misi harus cocok, kalau tidak save dihapus). Save dihapus saat misi selesai / mundur.

## Hasil uji (Unity Editor)
- Hint "Dari tujuan: 3 musuh bisa ditembak" tampil saat preview; garis hanya ke target yang bisa ditembak.
- UNDO: Shadow Recon gerak 1 tile → UNDO → kembali ke (7,1), AP 4/4. Bastion yang membuka musuh baru → undo otomatis tidak tersedia.
- SPEED 2x tersimpan dan tetap 2x setelah resume.
- Resume: Play dihentikan di giliran 2/3 → Mainkan Kampanye → "Pertempuran dilanjutkan dari auto-save giliran 3 (7 unit)". Prajurit yang gugur sebelum save tetap masuk laporan (luka parah / gugur), intel taktik tidak hilang. 0 error, 0 warning.
- Batasan: deployable (turret/decoy), area api/asam, dan status overwatch belum ikut disimpan (resume = tanpa itu).

## Trade-off Android
- JSON (JsonUtility) dipilih ketimbang binary: ±5–10 KB per save, ditulis 1x per giliran (bukan per frame) → biaya ±1 ms, mudah di-debug, tahan perubahan versi. Tulis atomik mencegah save korup bila app di-kill Android saat menulis.
- Undo hanya menyimpan 1 snapshot (posisi + AP) per unit, tanpa alokasi per frame.

---

# Tahap 16 — Boss 2x2 (Ratu Induk), Tutorial Prolog, Tooltip Tekan-Lama

## Setup
- Menu **Setup Tahap 16 (Boss & Tutorial)** (juga otomatis sekali, marker `Scenes/.stage16_done`):
  - Aset di `ScriptableObjects/Boss/`: `WD_BossAcidCannon` (4×14 Acid, 3 AP), `UD_BossBroodQueen` (HP 450, footprint 2, immobile), `BOSS_BroodQueen` (7 organ). `UnitRegistry.boss` diisi.
  - Battle_Test: objek **BossEncounter** dan **Tutorial**; `BossHudView`, `TooltipView`, `HudTooltips` di **BattleHUD**.
  - Geoscape: `TutorialLauncher` (tombol TUTORIAL kiri atas) di GeoscapeHud.
- Menu uji: **Uji Boss 2x2** dan **Mainkan Tutorial**. Cheat Editor: tombol **B** = hancurkan organ boss berikutnya.

## Boss multi-tile
- `UnitDefinition.footprintSize` (1–3) + `immobile`. `Unit` mendaftarkan semua tile footprint ke grid (anchor = pusat − offset), boss tidak bisa dipindah/di-mind-control.
- `BossAnatomy` (IDamageable per organ lewat `BossLimb` hitbox): damage → DamageResolver → armor organ → HP organ → diteruskan ke HP inti × `coreDamageMultiplier`.

| Organ | HP | Armor | Efek bila hancur |
|---|---|---|---|
| Karapas Inti | 180 | 6 | damage organ lain diteruskan ×1.5 |
| Mahkota Psionik | 60 | 0 | spread boss ×1.8 |
| Meriam Asam | 90 | 4 | boss tidak bisa menembak |
| Cakar Kiri/Kanan | 70 | 3 | keduanya hancur = tidak ada sapuan melee |
| Kantung Telur Kiri/Kanan | 50 | 0 | berhenti menetaskan minion |

- Awal giliran boss: **sapuan cakar** 25 dmg ke semua unit pemain yang bersebelahan. Awal giliran pemain setiap 2 giliran: tiap kantung telur utuh menetaskan 1 Crabman (maks 4 minion hidup).
- Kampanye: Nest Assault dengan evolusi alien ≥ 2 memunculkan boss (menggantikan 2 musuh biasa). HP organ ikut auto-save.

## Tutorial & tooltip
- `TutorialDirector`: 1 Bastion vs 3 Crabman latihan (AI mati). Langkah: **Cover** (tile bersinar) → **Free-Aim** ke tangan/kaki/kepala → **Skill**. Panel instruksi mengecil sendiri setelah 7 detik (tap untuk buka) agar tidak menutupi musuh. Tembakan latihan yang meleset/kena badan memulihkan AP.
- `LongPressTooltip` (tahan 0.45 dtk, geser >24 px = batal; klik tombol dibatalkan) pada tombol skill, pasif, item, overwatch, panel status unit, dan panel boss.

## Hasil uji (Unity Editor)
- Boss muncul di (4,8) 2x2, panel HP + organ tampil. Tekan-lama QUICK AIM → tooltip muncul, skill tidak terpicu.
- Autopilot F9 versi awal (meriam 2 AP, 4×16): pemain kalah di giliran 4 → meriam dijadikan 3 AP, 4×14. Setelah itu autopilot **MENANG di giliran 8** (Bastion tersisa 42/120 HP): karapas pecah, cakar kiri putus, 2× telur menetas, boss tumbang.
- Cheat B: semua efek organ (spread, meriam mati, cakar putus) + HUD "X" benar. Telur terus menetas sampai kantung dihancurkan.
- Tutorial: langkah 1 selesai saat masuk tile cover, panel mengecil, tap panel tidak ikut memilih tile, tembakan meleset → AP dipulihkan. 0 error.

## Trade-off Android
- Organ boss = primitive collider terpisah (7 collider) ketimbang mesh collider: raycast murah, tidak ada alokasi per frame. HUD boss & tooltip murni event-driven (update teks hanya saat organ berubah).
- Tooltip tekan-lama dipilih karena hover tidak ada di layar sentuh; ambang 24 px mencegah konflik dengan drag kamera.

---

# Tahap 17a — Pipeline Visual (tanpa bergantung render pipeline)

## Setup
- Menu **Setup Tahap 17 (Visual)** (otomatis sekali, marker `Scenes/.stage17_done`):
  - `Art/Palette/PAL_Units.png`: atlas 256x256 (16 baris kelas × 16 kolom slot warna), Point filter, tanpa mipmap. SO `ScriptableObjects/Visuals/PAL_Units`.
  - `Art/Placeholder/`: material palet per kolom (`M_Pal_*`) + prefab placeholder primitive: 4 helm (`HLM_Dome/Visor/Crest/Cap`), 3 ransel (`BPK_Box/Tanks/Radio`), `WPN_Rifle`, 3 mutasi (`MUT_HeadCarapace/AcidSpitter/LeapLegs`).
  - `Art/VFX/VFX_LimbBreak.prefab`: pecahan kubus (ParticleSystem mesh, burst 18).
  - `VP_Humanoid` (prajurit) dan `VP_Alien` (Crabman + bagian mutasi) dipasang ke field **Visual Profile** di semua UnitDefinition (kecuali turret/decoy/boss).
- Panduan model: **Docs/BlenderToUnity_Guide.md** (skala, sumbu, nama `Limb_*`/`Socket_*`, Mixamo, UV palet, budget tris).

## Arsitektur
- `UnitVisualController` (ditambahkan `UnitFactory` bila definisi punya profil): pasang model FBX atau pakai primitive, cari/buat socket Head/Back/Weapon/Legs, tempel helm+ransel (dipilih deterministik dari nama unit, jadi prajurit yang sama selalu berpenampilan sama), senjata, dan bagian mutasi (juga yang ditambahkan runtime lewat event baru `UnitAbilities.OnPassiveAdded`).
- Limb hancur → `UnitLimbs.OnAnyLimbDisabled` → efek `VfxPool` (pool ParticleSystem, tanpa Instantiate saat bertempur) + mesh limb disembunyikan (mode model; helm ikut hilang bila kepala hancur, senjata bila tangan kanan).
- Palet: `PaletteMaterialCache` menggeser UV ke baris kelas. Default **material varian per baris** (dibagi semua unit kelas itu, kompatibel SRP Batcher). Opsi `usePropertyBlock` untuk MaterialPropertyBlock.
- Boss: `BossLimbStats.visualPrefab` per organ (opsional). Hitbox tetap primitive tak terlihat, model disembunyikan saat organ hancur.

## Hasil uji (Unity Editor)
- Setup: "palet 10 kelas, 4 helm, 3 ransel, 3 mutasi, profil dipasang ke 11 UnitDefinition".
- Battle_Test: Marksman tampil dengan topi (HLM_Cap, warna kelas dari atlas), ransel radio, dan senapan. Cheat limb (1/3/4/5) → efek pecahan oranye muncul dari pool (3 instance prewarm dipakai ulang). 0 error.

## Trade-off Android
- **Material varian vs MaterialPropertyBlock**: di URP, MPB mengeluarkan renderer dari SRP Batcher (setiap unit jadi draw call mahal). 10 material varian per material dasar justru tetap di-batch. Di Built-in keduanya mirip. Karena itu default = varian.
- **Atlas 256x256 tanpa kompresi** (256 KB): kompresi ASTC/ETC merusak warna di tepi sel. Satu atlas untuk semua unit berarti tidak ada pergantian tekstur antar draw call.
- **Limb sebagai mesh terpisah** (5 SkinnedMeshRenderer per unit) menambah draw call dibanding 1 mesh. Tapi menyembunyikan limb cukup dengan `renderer.enabled`, tanpa blendshape atau shader dissolve. Untuk 20 unit hasilnya ±100 draw call yang di-batch oleh SRP Batcher.

---

# Tahap 18 — Peta Prosedural (Chunk), Biome, Waktu, Fog of War

## Setup
1. Menu **Tools > Turn Based Tactics > Setup Tahap 18 (Peta Prosedural)** (jalan otomatis sekali, penanda `Scenes/.stage18_done`). Membuat:
   - 24 `MapChunkDefinition` di `ScriptableObjects/Map/Chunks` (12 chunk 10×10 + versi 12×12: 2 PlayerSpawn, 2 EnemySpawn, 2 Objective, 6 TacticalFiller). Tata letak ditulis sebagai baris karakter di Inspector: `.` lantai, `h` half cover, `F` full cover, `b` barel, `n` sarang alien, `#` batu, `P` spawn pemain, `E` spawn musuh, `O` objektif.
   - 4 `BiomeThemeDefinition` (`BIO_Haven`, `BIO_Wasteland`, `BIO_AlienNest`, `BIO_PlayerBase`): warna lantai/cover, kepadatan tambahan, prefab opsional (isi prefab Blender di sini nanti).
   - 3 `TimeOfDayDefinition` (`TOD_Day/Dusk/Night`): arah & intensitas matahari, ambient, fog, jarak pandang 12/9/6 tile.
   - Di Battle_Test: `MapBuilder`, `FogOfWarSystem`, `SelectionCameraFocus`. Level uji lama (Obstacles/HalfCovers/Barrels) disembunyikan otomatis saat peta prosedural aktif.
2. **Uji Peta Prosedural**: Play dengan seed acak. **Validasi 10 Peta**: seed 1001–1010 → `Logs/MapValidation.txt` (peta ASCII + laporan A*).
3. Kampanye: `MissionBridge` mengirim `MapRequest` (seed misi; HavenDefense→Haven, NestAssault→Sarang Alien, lainnya Wasteland; jam 6–16 siang, 17–19 senja, lainnya malam).

## Arsitektur
- `MapGenerator` (C# murni, bisa diuji di Editor): slot 3×3/4×4, PlayerSpawn di baris 0, EnemySpawn di baris terakhir, Objective di tengah; pilihan berbobot + rotasi acak 0/90/180/270; validasi A* (8 arah, tanpa potong sudut) P→O dan E→O; maksimal 8 percobaan lalu buka koridor L.
- `MapLayout` mengimplementasikan `IGridLayoutSource` → `LevelGrid` membaca layout langsung (tanpa Physics scan 48×48). Cover dirusak → `LevelGrid.ScanObstacles(center, radius)` hanya memindai area sekitar.
- `ChunkedTileMesh`: grid visual & fog = mesh vertex-color per blok 16×16; hanya blok yang berubah di-upload (`Flush`).
- `FogOfWarSystem`: unexplored / seen / visible, garis pandang Bresenham, dihitung ulang hanya saat event (gerak, giliran, unit mati). Musuh di kabut disembunyikan, tidak bisa dibidik, preview tidak tampil, kamera AI tidak fokus ke sana (hook statis `Unit.HiddenFromPlayerQuery`).
- `SquadSpawner.Zones` (`ISpawnZones`) → unit muncul di zona P/E chunk dan menghadap zona lawan.

## Hasil uji (Unity Editor)
- Validasi 10 peta: **10/10 valid**, semua lolos di percobaan pertama (30×30 s/d 48×48, 4 biome).
- Uji main 30×30 Haven siang: peta, fog, spawn, kamera OK; autopilot F9 menang di giliran 10; 0 error.

## Trade-off Android
- Mesh vertex-color per blok vs 1 quad/tile: 48×48 = 2304 tile → 9 mesh, 9 draw call, update parsial. Pooling quad akan ~2304 GameObject.
- Fog dihitung per event, bukan per frame: O(unit × r²) ≈ 6 × 450 sel — murah di HP kelas menengah.
- Cover masih primitive Cube + collider; nanti ganti prefab Blender via `BiomeThemeDefinition` (static batching disarankan).

---

# Tahap 17b — Migrasi URP, Toon Shader, Post-Processing Android

## Setup (otomatis)
1. `UrpInstaller` memasang paket **URP** (versi rekomendasi Editor; di proyek ini 17.6.0) lalu menyalakan define `TBT_URP` (Standalone + Android).
2. `Stage17bUrpSetup` (menu **Setup Tahap 17b (URP Toon)**, otomatis sekali) membuat `Assets/_Project/Settings/URP/`:
   - `TBT_URP_Renderer` (Forward) + `TBT_URP_Mobile` (HDR R11G11B10, MSAA off, render scale 1, SRP Batcher on, shadow 1024 / 40 m / 1 cascade / hard, additional lights off, depth & opaque texture off).
   - `TBT_PostFX` (Volume Profile): Tonemapping **ACES**, Bloom (threshold 1.1, intensitas 0.35, quarter-res, HQ filtering off), Color Adjustments (exposure +0.15, saturasi +12), Vignette 0.18.
   - Semua material Standard di `Assets/_Project` → **TBT/Toon** (warna, tekstur, tiling/offset ikut). Partikel → URP Particles/Unlit. Material `Sprites/Default` (grid, fog, garis, reticle) tetap: sudah jalan di URP.
   - Global Volume + post-processing kamera di Battle_Test & Geoscape. TBT/Toon masuk Always Included Shaders.
3. `RenderShaders` (Visuals) memilih shader untuk material yang dibuat lewat kode: TBT/Toon → URP/Lit → Standard.

## TBT/Toon (`Assets/_Project/Shaders/TBT_Toon.shader`)
- Cel 2 atau 3 tingkat (`_Steps`), tepi lembut `_StepSoftness`, warna bayangan `_ShadowTint`, rim light, ambient SH.
- `_MinLight` (0.32): lantai cahaya agar unit tetap terbaca di peta malam (ditambahkan setelah uji: tanpa ini unit hampir hitam).
- Vertex color opsional (`Use Vertex Color`), fog Unity (Tahap 18), shadow caster + depth pass, SRP Batcher compatible, GPU instancing.

## Uji
- Menu **Uji Peta - Biome & Waktu Berikutnya**: tiap klik memainkan kombinasi berikutnya dari 12 (4 biome × siang/senja/malam).
- Hasil: 0 material pink (battle, Geoscape, cover hancur, ledakan), Haven siang / Wasteland senja / Sarang Alien malam terbaca, 0 error.

## Trade-off Android
- Forward (bukan Forward+/Deferred): cuma 1 cahaya; lebih murah di GPU tile-based.
- Bloom quarter-res + ACES ≈ 2 pass fullscreen kecil. Kalau HP kelas bawah drop FPS, matikan Bloom dulu, ACES tetap.
- Hard shadow 1 cascade: cocok dengan gaya toon dan paling murah.

---

# Tahap 17c — Aset Prototipe Blender + Uji Socket

- `Tools/Blender/tbt_prototype_assets.py` membuat `SK_Soldier_Base`, `WPN_AssaultRifle`, `SK_Crabman` (low-poly chunky, UV ke atlas palet) dan mengekspor FBX ke `Art/Models`. Dijalankan di proses Blender terpisah (`--background --factory-startup`).
- Menu **Setup Tahap 17c (Model Prototipe)**: import setting FBX, remap material `M_Palette` → `M_Palette_Model` (TBT/Toon + atlas), pasang ke `VP_Humanoid` (model + senapan default) dan `VP_Alien`.
- Uji socket di pertempuran: **M** penanda sumbu socket, **H/J/K** ganti helm/ransel/senjata unit terpilih (Editor). Detail + checklist ekspor FBX: `Docs/BlenderToUnity_Guide.md` bagian 9.
- Hasil: socket depan (+Z) searah dada & laras, warna kelas dari palet benar, Crabman memakai baris alien, limb hancur menyembunyikan mesh, autopilot menang giliran 3, 0 error.

---

# Tahap 19 — Build Android + polish mobile

## Setup
1. Pasang modul **Android Build Support** (+ OpenJDK, Android SDK & NDK) untuk Unity 6000.6.11f1 lewat Unity Hub > Installs > ⚙ > Add Modules.
2. **Tools > Turn Based Tactics > Setup Tahap 19 (Android)**: package `com.tbt.turnbasedtactics`, IL2CPP + ARM64, minSdk 26, Vulkan lalu OpenGLES3, landscape kiri/kanan, stripping Low, render di luar safe area (HUD dijaga SafeAreaFitter), scene build: Geoscape (0) + Battle_Test (1). Console menulis apakah modul Android sudah ada.
3. **Build APK (Development)** → `Builds/Android/TBT_dev.apk` (Development Build + Autoconnect Profiler). **Build APK (Release)** → `TBT_release.apk` (debug keystore; ganti keystore sendiri sebelum Play Store, dan pakai AAB). Ringkasan di `Logs/BuildReport.txt`.
4. Pasang ke HP: aktifkan USB debugging, lalu `adb install -r Builds/Android/TBT_dev.apk` (atau salin APK ke HP).

## Alat uji di HP
- **PerfOverlay** (Development Build & Editor): FPS rata-rata, frame terburuk, RAM dialokasikan/dicadangkan, heap managed, preset grafis, resolusi. HP: ketuk 3 jari untuk tampil/sembunyi. Editor: F10. Warna teks kuning/merah bila FPS di bawah target.
- **Preset grafis** (`GraphicsQuality`, tombol **GFX** di HUD pertempuran, tersimpan di PlayerPrefs):

| Preset | Render scale | Bayangan | Bloom/Vignette/HDR | FPS |
|---|---|---|---|---|
| RENDAH | 0.7 | mati | mati | 30 |
| SEDANG | 0.85 | 25 m | aktif | 30 |
| TINGGI | 1.0 | 40 m | aktif | 60 |

  Default pertama dipilih dari RAM HP (≤3 GB rendah, ≤6 GB sedang). Pipeline asset & volume profile disalin saat runtime, jadi file aset tidak berubah.

## Polish HUD
- Tombol TUTORIAL di Geoscape pindah ke kiri bawah di atas MARKAS (dulu menimpa banner darurat di kiri atas).

## Yang diukur di HP (isi setelah uji)
- FPS di peta 48×48 malam + fog, 8 vs 12 unit, tiap preset.
- RAM puncak (target < 1 GB di HP 4 GB), suhu setelah 15 menit.

## Tahap 19b — Area sentuh minimum (UI/UX Android)

- `UI/TouchTargets`: setiap tombol uGUI yang lebih kecil dari **110 unit** (≈48dp ≈ 7,7 mm di HP 6,5") otomatis diberi child `HitArea` (Image transparan, `cullTransparentMesh` → tidak digambar, `LayoutElement.ignoreLayout`). Visual tombol tidak berubah, hanya area ketuk yang melebar. Diterapkan saat scene dimuat + sekali lagi sebelum frame pertama digambar (HUD yang dibangun di `Start`), serta oleh `RuntimeUi.NewButton`, `GeoscapeHud`, dan `AbilityBarView`.
- **Tools > Turn Based Tactics > Audit UI Sentuh (Play Mode)**: cek tombol terlalu kecil, tumpang-tindih area ketuk, dan font < 22. Hasil di `Logs/UiAudit.txt`.
- Hasil uji Editor: Geoscape 11 tombol / Battle 10 tombol → 0 terlalu kecil, 0 tumpang-tindih, 0 teks kecil. Tombol TUTORIAL Geoscape dibesarkan ke 240x110 agar area ketuknya tidak menimpa MARKAS.
- Unity 6000.6.12f1 + Android Build Support diinstal ke `F:\TURN BASED TACTIC\UnityEditors` (Unity Hub masih meminta izin admin/UAC sekali).

## Tahap 19c — Tombol Back Android + daya

- `UI/BackButtonRouter` (otomatis, DontDestroyOnLoad): satu-satunya pembaca `KeyCode.Escape` (= tombol Back Android). Handler LIFO lewat `IBackHandler`: panel yang terakhir dibuka ditutup duluan, Free-Aim dibatalkan. Bila tidak ada yang ditutup: toast "Tekan Kembali sekali lagi untuk keluar", Back kedua dalam 2 detik → `Application.Quit()` (kampanye disimpan di `GeoscapeManager.OnApplicationQuit`, battle sudah auto-save tiap giliran).
- `UI/BackClosable`: pasang di root panel modal, Back = menekan tombol tutupnya (SQUAD/SELESAI, daftar/TUTUP, notifikasi/OK di Geoscape).
- `Screen.sleepTimeout = NeverSleep`: layar tidak padam saat pemain berpikir di giliran (OS tetap mematikan saat app di background).
- Perbaikan: `DestructibleCover.RestoreState` bisa dipanggil sebelum `Awake` saat lanjut dari auto-save → NullReferenceException. Sekarang inisialisasi malas (`EnsureInitialized`).
- Uji Editor (Esc): notifikasi hasil misi dan panel SQUAD tertutup, toast keluar muncul lalu Back kedua mencatat `[Back] Keluar aplikasi.`; battle lanjutan dari auto-save tanpa error, autopilot menang.

## Tahap 19d — Build APK pertama (Unity 6000.6.12f1)

- Proyek dibuka dengan **Unity 6000.6.12f1** (terpasang di `F:\TURN BASED TACTIC\UnityEditors`, modul Android + OpenJDK + SDK/NDK).
- `Builds/Android/TBT_dev.apk` = **37,3 MB** (Development, overlay FPS aktif, 3,6 menit build pertama). `Builds/Android/TBT_release.apk` = **28,2 MB** (2,1 menit). Keduanya 0 error.
- Catatan: angka "Complete build size" di log Unity (572 MB) adalah data sebelum dikemas (termasuk simbol native IL2CPP), bukan ukuran APK. `Logs/BuildReport.txt` sekarang menulis ukuran file APK yang sebenarnya.
- Pasang ke HP: salin APK ke HP lalu buka (izinkan "Install unknown apps"), atau `adb install -r Builds/Android/TBT_dev.apk`. Release masih ditandatangani debug keystore Unity: ganti keystore sendiri sebelum Play Store.

## Tahap 19e — Optimasi ukuran build Android

Menu **Tools > Turn Based Tactics > Optimasi Ukuran Android (Audit + Terapkan)** → `Logs/SizeAudit.txt`.

- **Audit**: `Assets` hanya ±2,2 MB di disk (mayoritas script). Isi APK didominasi library engine (Unity + IL2CPP), splash logo Unity Personal (2,7 MB, wajib untuk lisensi Personal) dan tekstur film grain bawaan URP.
- **Tekstur** (`AndroidImportRules`, berlaku juga untuk aset baru): palet `ASTC 4x4` (sel 16 px = blok 4x4 satu warna → warna identik, 4x lebih kecil dari RGBA32); UI/Sprite `ASTC 6x6` max 1024 tanpa mipmap; lingkungan `ASTC 8x8` max 1024; prop/placeholder `ASTC 8x8` max 512; VFX `ASTC 6x6` max 512; karakter/senjata `ASTC 6x6` max 1024; Read/Write OFF.
- **Model**: Mesh Compression Medium, Read/Write OFF, Animation Compression Optimal.
- **Audio** (belum ada file; aturan siap): Vorbis 60%, BGM (folder Music/BGM atau `BGM_*`) Streaming, SFX Decompress On Load.
- **Player Settings**: IL2CPP + ARM64 saja, Managed Stripping **Medium** + `Assets/_Project/link.xml` (Assembly-CSharp & UnityEngine.UI utuh), Strip Engine Code ON, Optimize Mesh Data ON, IL2CPP Code Generation "Optimize Size". `ShaderVariantStripper` membuang varian `DEBUG_DISPLAY` di Release (URP sudah memangkasnya, jadi 2.562 → 2.562).
- **Hasil**: `TBT_release.apk` **28,2 MB → 23,0 MB (−18%)**, 0 error. Uji Editor: warna palet karakter tetap, battle autopilot menang, 0 error/warning.
