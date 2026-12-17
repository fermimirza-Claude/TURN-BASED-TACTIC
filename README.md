# TURN-BASED-TACTIC

Game turn-based tactics 3D/2.5D untuk Android (Unity 6, C#), terinspirasi Phoenix Point:
grid A*, 4 AP per unit, cover & LoS, limb system, free-aim ballistics.

## Struktur Folder

```
Assets/
├── _Project/                 # Semua aset milik game ini (underscore = selalu di atas)
│   ├── Art/                  # Animations, Materials, Models, Textures
│   ├── Audio/                # Music, SFX
│   ├── Prefabs/              # Grid, Units, Environment, UI, VFX
│   ├── Scenes/
│   ├── ScriptableObjects/    # Data: Weapons, UnitClasses, Enemies
│   ├── Scripts/
│   │   ├── Core/             # Game state, turn manager, service umum
│   │   ├── Grid/             # GridSystem, GridObject, LevelGrid, visual grid
│   │   ├── CameraSystem/     # CameraController
│   │   ├── Input/            # TacticalInputReader (touch/mouse/keyboard)
│   │   ├── Units/            # Unit, limb system
│   │   ├── Actions/          # Move, Shoot, Overwatch (berbasis AP)
│   │   ├── Combat/           # Ballistics, cover, LoS
│   │   ├── Data/             # Definisi ScriptableObject
│   │   ├── UI/
│   │   └── Debugging/        # Script tes yang tidak masuk gameplay
│   ├── Settings/             # Render pipeline, input, quality asset
│   └── UI/                   # Sprite, font, layout UI
└── Plugins/                  # Aset pihak ketiga
```

## Tahap 1: Grid & Kamera

| Script | Fungsi |
|---|---|
| `GridPosition` | Struct koordinat tile (x, z) tanpa alokasi GC |
| `GridSystem<T>` | Grid generik C# murni: World ↔ Grid, validasi, raycast layar ke lantai |
| `GridObject` | Data tile: occupant + obstacle, event `OnChanged` |
| `IGridOccupant` | Interface untuk unit/objek yang menempati tile |
| `LevelGrid` | MonoBehaviour singleton: membuat grid, scan obstacle, API occupant, Gizmos |
| `GridDebugObject` | Label koordinat/status per tile (TextMesh, debug saja) |
| `GridSystemVisual` | Semua tile dalam 1 Mesh (1 draw call), warna per tile |
| `TacticalInputReader` | Input touch/mouse/keyboard → pan, twist, pinch, tap |
| `CameraController` | Kamera orbit taktis: geser, putar, zoom dengan smoothing |
| `GridTester` | Tes: klik/tap tile, hover, Shift+klik toggle obstacle |
| `DebugGridOccupant` | Unit dummy untuk menguji status "occupied" |

### Kontrol

| Aksi | Android | Editor |
|---|---|---|
| Geser kamera | Drag 1 jari | Drag klik kiri / tengah, WASD |
| Putar kamera | Putar 2 jari | Drag klik kanan, Q / E |
| Zoom | Pinch 2 jari | Scroll, R / F |
| Pilih tile | Tap | Klik kiri |
| Toggle obstacle (tes) | - | Shift + klik |

Panduan pasang Scene: [Docs/Tahap1-Setup.md](Docs/Tahap1-Setup.md).
