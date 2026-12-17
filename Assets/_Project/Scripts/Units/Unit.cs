using System;
using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Data;
using TurnBasedTactics.Grid;
using TurnBasedTactics.Pathfinding;
using UnityEngine;

namespace TurnBasedTactics.Units
{
    /// <summary>
    /// Unit di medan tempur: pemilik Action Points (AP), posisi grid, dan gerak sepanjang jalur.
    /// Logika gerak murni di sini; keputusan "mau ke mana" ada di UnitActionSystem (pemain) atau AI (nanti).
    ///
    /// Aturan AP gerak:
    ///   1 AP = TilesPerActionPoint * 10 movement point (lurus 10, diagonal 14).
    ///   Biaya AP sebuah jalur = ceil(biayaJalur * MoveCostMultiplier / pointPerAP).
    ///   MoveCostMultiplier disiapkan untuk limb system (kaki rusak = gerak lebih mahal).
    /// </summary>
    public class Unit : MonoBehaviour, IGridOccupant, IDamageable
    {
        private static readonly List<Unit> allUnits = new List<Unit>();

        /// <summary>Semua unit aktif di Scene (registry ringan, tanpa FindObjectsOfType).</summary>
        public static IReadOnlyList<Unit> AllUnits => allUnits;

        /// <summary>
        /// Tahap 18: diisi FogOfWarSystem. true = unit tertutup kabut bagi pemain (tidak ditampilkan & tidak bisa dibidik).
        /// Hook statis supaya Combat/AI/Actions tidak bergantung ke lapisan Map.
        /// </summary>
        public static Func<Unit, bool> HiddenFromPlayerQuery { get; set; }

        public bool IsHiddenFromPlayer => HiddenFromPlayerQuery != null && HiddenFromPlayerQuery(this);

        /// <summary>Dipanggil saat AP unit mana pun berubah.</summary>
        public static event Action<Unit> OnAnyActionPointsChanged;

        /// <summary>
        /// Dipanggil setiap unit mana pun tiba di tile baru saat berjalan (posisi grid sudah diperbarui).
        /// Dipakai Overwatch untuk memotong gerakan di tengah jalan.
        /// </summary>
        public static event Action<Unit> OnAnyUnitTileReached;

        /// <summary>Dipanggil saat unit mana pun mati.</summary>
        public static event Action<Unit> OnAnyUnitDied;

        /// <summary>Parameter: unit, jumlah HP yang benar-benar dipulihkan.</summary>
        public static event Action<Unit, int> OnAnyUnitHealed;

        /// <summary>Parameter: unit, info damage final (setelah armor & modifier). Dipakai statistik/UI.</summary>
        public static event Action<Unit, DamageInfo> OnAnyUnitDamaged;

        /// <summary>Parameter: unit yang berpindah faksi (Mind Control) atau kembali.</summary>
        public static event Action<Unit> OnAnyFactionChanged;

        /// <summary>Parameter: unit, damage yang diterima.</summary>
        public event Action<Unit, int> OnDamaged;
        public event Action<Unit> OnDied;

        public event Action<Unit> OnActionPointsChanged;
        public event Action<Unit> OnMoveStarted;
        public event Action<Unit> OnMoveFinished;

        [SerializeField] private UnitDefinition definition;

        [Tooltip("Centang untuk unit musuh (tidak bisa dipilih pemain).")]
        [SerializeField] private bool isEnemy;

        private int actionPoints;
        private int hitPoints;
        private int startingHitPoints = -1; // >0 = HP awal dari roster kampanye (luka terbawa antar misi)
        private UnitLimbs limbs;
        private UnitInventory inventory;
        private UnitAbilities abilities;
        private bool factionFlipped;
        private GridPosition gridPosition;
        private bool isRegistered;

        // Gerak: daftar waypoint dunia dipakai ulang supaya tidak alokasi setiap kali bergerak.
        private readonly List<Vector3> waypoints = new List<Vector3>(32);
        private readonly List<GridPosition> waypointGrid = new List<GridPosition>(32);
        private int waypointIndex;
        private bool isMoving;
        private bool isMovementPaused;
        private bool isOnOverwatch;
        private Action onMoveComplete;

        public UnitDefinition Definition => definition;

        /// <summary>Faksi saat ini. Mind Control membalik faksi sementara (lihat SetFactionFlipped).</summary>
        public bool IsEnemy => isEnemy != factionFlipped;

        /// <summary>Faksi asli (sebelum Mind Control).</summary>
        public bool IsOriginallyEnemy => isEnemy;
        public bool IsMindControlled => factionFlipped;

        /// <summary>Objek yang dipasang skill (turret, decoy): tidak dipilih pemain & tidak dihitung menang/kalah.</summary>
        public bool IsDeployable => definition != null && definition.IsDeployable;

        /// <summary>Unit "prajurit" yang dihitung untuk menang/kalah dan bisa dipilih/diperintah.</summary>
        public bool IsSoldier => !IsDead && !IsDeployable;
        public bool IsMoving => isMoving;
        public bool IsMovementPaused => isMovementPaused;

        /// <summary>Status siaga Overwatch (diatur OverwatchSystem; ditampilkan di label "OW").</summary>
        public bool IsOnOverwatch
        {
            get => isOnOverwatch;
            set
            {
                if (isOnOverwatch == value)
                {
                    return;
                }

                isOnOverwatch = value;
                if (isRegistered && LevelGrid.Instance != null)
                {
                    LevelGrid.Instance.NotifyGridObjectChanged(gridPosition);
                }
            }
        }
        public int ActionPoints => actionPoints;
        public int MaxActionPoints => definition != null ? definition.MaxActionPoints : 4;
        public GridPosition GridPosition => gridPosition;
        public int HitPoints => hitPoints;
        public int MaxHitPoints => definition != null ? definition.MaxHitPoints : 100;
        public bool IsDead => hitPoints <= 0;

        /// <summary>Sudah terdaftar di grid (Start selesai). Unit spawn runtime belum terdaftar di frame pembuatannya.</summary>
        public bool IsRegistered => isRegistered;
        public WeaponDefinition Weapon => definition != null ? definition.PrimaryWeapon : null;

        /// <summary>Limb system (boleh null bila unit tidak punya hitbox bagian tubuh).</summary>
        public UnitLimbs Limbs => limbs;

        /// <summary>Item yang dibawa unit (granat, medkit). Tidak pernah null.</summary>
        public UnitInventory Inventory => inventory;

        /// <summary>Kelas, skill aktif/pasif, dan status effect. Tidak pernah null (ditambahkan di Awake).</summary>
        public UnitAbilities Abilities => abilities;

        /// <summary>Nama kelas (mis. "Vanguard") atau nama definisi bila tanpa kelas.</summary>
        public string ClassName => abilities != null && abilities.UnitClass != null
            ? abilities.UnitClass.DisplayName
            : (definition != null ? definition.DisplayName : name);

        /// <summary>
        /// True bila collider milik unit ini (root atau hitbox bagian tubuh di child).
        /// Transform.IsChildOf murah (jalan naik parent) dan tidak alokasi.
        /// </summary>
        public bool OwnsCollider(Collider other) => other != null && other.transform.IsChildOf(transform);

        /// <summary>Sisi kotak tile yang ditempati (1 normal, 2 = boss 2x2). GridPosition = tile jangkar (x,z terkecil).</summary>
        public int FootprintSize => definition != null ? definition.FootprintSize : 1;

        /// <summary>Unit berakar: tidak bisa berpindah tile (AI tidak bergerak, kebal dorongan & Mind Control).</summary>
        public bool IsImmobile => definition != null && (definition.Immobile || definition.FootprintSize > 1);

        /// <summary>
        /// Senjata utama dimatikan oleh sistem luar (mis. organ Meriam Asam boss hancur). Dicek di semua jalur menembak
        /// (FreeAim, AI, Overwatch, Return Fire) lewat <see cref="CanFireWeapon"/>.
        /// </summary>
        public bool WeaponDisabled { get; set; }

        /// <summary>Pengali spread dari sistem luar (mis. Mahkota Psionik boss hancur). 1 = normal.</summary>
        public float ExternalSpreadMultiplier { get; set; } = 1f;

        /// <summary>Senjata utama bisa dipakai: ada senjata, tidak dimatikan, dan limb mengizinkan.</summary>
        public bool CanFireWeapon(out string reason)
        {
            if (Weapon == null)
            {
                reason = "Tidak punya senjata.";
                return false;
            }

            if (WeaponDisabled)
            {
                reason = "Senjata hancur.";
                return false;
            }

            if (limbs != null)
            {
                return limbs.CanUseWeapon(Weapon, out reason);
            }

            reason = string.Empty;
            return true;
        }

        /// <summary>True bila tile ini termasuk kotak yang ditempati unit (untuk unit 2x2).</summary>
        public bool OccupiesTile(GridPosition tile)
        {
            int size = FootprintSize;
            return tile.x >= gridPosition.x && tile.x < gridPosition.x + size &&
                   tile.z >= gridPosition.z && tile.z < gridPosition.z + size;
        }

        /// <summary>Titik tengah kotak footprint di dunia (sama dengan posisi tile untuk unit 1x1).</summary>
        public static Vector3 FootprintCenterOffset(int size, float cellSize)
        {
            float half = (size - 1) * cellSize * 0.5f;
            return new Vector3(half, 0f, half);
        }

        /// <summary>Pengali biaya gerak dari limb (kaki hancur). Diatur UnitLimbs.</summary>
        public float LimbMoveCostMultiplier { get; set; } = 1f;

        /// <summary>
        /// Pengali biaya gerak total (1 = normal) = limb x modifier kelas/status (mis. Bloodlust membuat gerak lebih murah).
        /// Dibaca saat menghitung jangkauan (event), bukan tiap frame.
        /// </summary>
        public float MoveCostMultiplier =>
            LimbMoveCostMultiplier * (abilities != null ? abilities.GetMoveCostMultiplier() : 1f);

        /// <summary>Biaya AP menembak senjata utama setelah modifier (Quick Aim -1, Adrenaline = 1).</summary>
        public int ShotCost => Weapon == null ? 0 : GetActionCost(ActionKind.Shoot, Weapon.ActionPointCost, null);

        /// <summary>Biaya AP memakai item setelah modifier (Extra Pockets: granat -1 AP).</summary>
        public int GetItemCost(ItemDefinition item) => item == null ? 0 : GetActionCost(ActionKind.Item, item.ActionPointCost, item);

        /// <summary>Biaya AP aksi apa pun setelah modifier kelas & status (minimal 0).</summary>
        public int GetActionCost(ActionKind kind, int baseCost, ScriptableObject source) =>
            abilities != null ? abilities.ModifyActionCost(kind, baseCost, source) : baseCost;

        public string OccupantName
        {
            get
            {
                if (definition == null)
                {
                    return name;
                }

                // Dibaca hanya saat label tile di-refresh (event), bukan tiap frame.
                string header = isOnOverwatch ? $"{ClassName} [OW]" : ClassName;
                if (abilities != null && abilities.StatusLabel.Length > 0)
                {
                    header = $"{header}\n{abilities.StatusLabel}";
                }
                return limbs != null && limbs.StatusText.Length > 0
                    ? $"{header}\n{actionPoints} AP | {hitPoints} HP\n{limbs.StatusText}"
                    : $"{header}\n{actionPoints} AP | {hitPoints} HP";
            }
        }
        public Transform OccupantTransform => transform;

        /// <summary>Movement point yang didapat dari 1 AP.</summary>
        public int MovePointsPerActionPoint =>
            (definition != null ? definition.TilesPerActionPoint : 3) * GridPathfinder.StraightCost;

        private void OnEnable()
        {
            allUnits.Add(this);
        }

        private void OnDisable()
        {
            allUnits.Remove(this);
        }

        private void Awake()
        {
            limbs = GetComponent<UnitLimbs>();
            inventory = new UnitInventory(this, definition != null ? definition.StartingItems : null);

            // Komponen kelas/skill/status dipasang otomatis (sekali, di Awake) supaya semua unit,
            // termasuk musuh tanpa kelas, bisa menerima status effect (Burn, Stun, ...).
            abilities = GetComponent<UnitAbilities>();
            if (abilities == null)
            {
                abilities = gameObject.AddComponent<UnitAbilities>();
            }

            abilities.Initialize(this);
        }

        /// <summary>
        /// Isi data unit yang dibuat saat runtime (UnitFactory / skill Deploy). Panggil saat GameObject masih
        /// NONAKTIF, sebelum SetActive(true), supaya Awake membaca definisi yang benar.
        /// </summary>
        public void InitializeRuntime(UnitDefinition unitDefinition, bool enemy)
        {
            definition = unitDefinition;
            isEnemy = enemy;
        }

        /// <summary>
        /// HP awal saat Start (prajurit kampanye yang masih terluka). Panggil sebelum Start berjalan,
        /// mis. langsung setelah UnitFactory membuat unit.
        /// </summary>
        public void SetStartingHitPoints(int value)
        {
            startingHitPoints = value;
        }

        /// <summary>Mind Control: balik faksi sementara (true) atau kembalikan (false).</summary>
        public void SetFactionFlipped(bool flipped)
        {
            if (factionFlipped == flipped)
            {
                return;
            }

            factionFlipped = flipped;
            if (isOnOverwatch && OverwatchSystem.Instance != null)
            {
                OverwatchSystem.Instance.CancelOverwatch(this);
            }

            OnAnyFactionChanged?.Invoke(this);
            if (isRegistered && LevelGrid.Instance != null)
            {
                LevelGrid.Instance.NotifyGridObjectChanged(gridPosition);
            }
        }

        private void Start()
        {
            if (definition == null)
            {
                Debug.LogWarning($"Unit '{name}' belum punya UnitDefinition; memakai nilai default.", this);
            }

            actionPoints = MaxActionPoints;
            hitPoints = startingHitPoints > 0 ? Mathf.Min(startingHitPoints, MaxHitPoints) : MaxHitPoints;

            LevelGrid levelGrid = LevelGrid.Instance;
            // Unit 2x2: transform berada di TENGAH kotak; tile jangkar = tengah dikurangi setengah kotak.
            Vector3 offset = FootprintCenterOffset(FootprintSize, levelGrid.CellSize);
            gridPosition = levelGrid.GetGridPosition(transform.position - offset);

            // Paskan ke tengah tile/kotak, pertahankan tinggi Y (pivot capsule di tengah badan).
            Vector3 snapped = levelGrid.GetWorldPosition(gridPosition) + offset;
            transform.position = new Vector3(snapped.x, transform.position.y, snapped.z);

            RegisterFootprint(levelGrid);
            isRegistered = true;
            NotifyActionPointsChanged();
        }

        private void OnDestroy()
        {
            if (isRegistered && LevelGrid.Instance != null)
            {
                UnregisterFootprint(LevelGrid.Instance);
            }
        }

        /// <summary>Daftarkan unit di semua tile footprint (1 tile untuk unit biasa) supaya tile itu tidak bisa dilewati.</summary>
        private void RegisterFootprint(LevelGrid levelGrid)
        {
            int size = FootprintSize;
            for (int x = 0; x < size; x++)
            {
                for (int z = 0; z < size; z++)
                {
                    GridPosition tile = new GridPosition(gridPosition.x + x, gridPosition.z + z);
                    if (levelGrid.IsValidGridPosition(tile))
                    {
                        levelGrid.AddOccupantAtGridPosition(tile, this);
                    }
                }
            }
        }

        private void UnregisterFootprint(LevelGrid levelGrid)
        {
            int size = FootprintSize;
            for (int x = 0; x < size; x++)
            {
                for (int z = 0; z < size; z++)
                {
                    GridPosition tile = new GridPosition(gridPosition.x + x, gridPosition.z + z);
                    if (levelGrid.IsValidGridPosition(tile))
                    {
                        levelGrid.RemoveOccupantAtGridPosition(tile, this);
                    }
                }
            }
        }

        private void Update()
        {
            if (isMoving && !isMovementPaused)
            {
                TickMovement(Time.deltaTime);
            }
        }

        // ------------------------------------------------------------------
        // Action Points
        // ------------------------------------------------------------------

        /// <summary>Biaya movement point maksimum yang masih bisa dibayar dengan AP tersisa.</summary>
        public int GetMaxMoveCost()
        {
            // Dibagi multiplier: kaki rusak (x2) = jangkauan efektif setengahnya.
            return Mathf.FloorToInt(actionPoints * MovePointsPerActionPoint / Mathf.Max(0.01f, MoveCostMultiplier));
        }

        /// <summary>Konversi biaya jalur (movement point) ke AP, dibulatkan ke atas.</summary>
        public int GetActionPointCostForPath(int pathCost)
        {
            if (pathCost <= 0)
            {
                return 0;
            }

            float scaledCost = pathCost * MoveCostMultiplier;
            return Mathf.CeilToInt(scaledCost / MovePointsPerActionPoint);
        }

        public bool CanSpendActionPoints(int amount) => amount >= 0 && actionPoints >= amount;

        public bool TrySpendActionPoints(int amount)
        {
            if (!CanSpendActionPoints(amount))
            {
                return false;
            }

            actionPoints -= amount;
            NotifyActionPointsChanged();
            return true;
        }

        public void ResetActionPoints()
        {
            actionPoints = MaxActionPoints;
            NotifyActionPointsChanged();
        }

        /// <summary>Tambah/kurangi AP (Stun, War Cry, Rapid Clearance). Dibatasi 0..MaxActionPoints.</summary>
        public void ModifyActionPoints(int delta)
        {
            int next = Mathf.Clamp(actionPoints + delta, 0, MaxActionPoints);
            if (next == actionPoints)
            {
                return;
            }

            actionPoints = next;
            NotifyActionPointsChanged();
        }

        private void NotifyActionPointsChanged()
        {
            OnActionPointsChanged?.Invoke(this);
            OnAnyActionPointsChanged?.Invoke(this);

            // Label debug membaca OccupantName (berisi AP), jadi minta tile-nya refresh.
            if (isRegistered && LevelGrid.Instance != null)
            {
                LevelGrid.Instance.NotifyGridObjectChanged(gridPosition);
            }
        }

        // ------------------------------------------------------------------
        // Damage
        // ------------------------------------------------------------------

        /// <summary>
        /// Damage tanpa bagian tubuh (unit tanpa limb, turret/decoy, damage-over-time).
        /// Modifier kelas/status & armor diterapkan di DamageResolver bila belum.
        /// </summary>
        public void TakeDamage(DamageInfo info)
        {
            if (IsDead)
            {
                return;
            }

            if (!info.Resolved)
            {
                DamageResolver.Resolve(this, ref info, null);
            }

            ApplyResolvedDamage(info);
        }

        /// <summary>Pintasan untuk damage sederhana (cheat Editor, lingkungan).</summary>
        public void TakeDamage(int amount, Vector3 hitPoint, Vector3 hitDirection) =>
            TakeDamage(new DamageInfo(amount, DamageType.Ballistic, null, hitPoint, hitDirection));

        /// <summary>
        /// Tahap terakhir pipeline: kurangi HP total. Dipanggil UnitLimbs (setelah damage bagian tubuh)
        /// atau TakeDamage. Juga memicu hook pasca-serangan (Toxic Payload, Return Fire) dan kredit kill.
        /// </summary>
        public void ApplyResolvedDamage(DamageInfo info)
        {
            if (IsDead || info.Amount <= 0)
            {
                return;
            }

            hitPoints = Mathf.Max(0, hitPoints - info.Amount);
            OnDamaged?.Invoke(this, info.Amount);
            OnAnyUnitDamaged?.Invoke(this, info);
            Debug.Log($"[Unit] '{name}' kena {info.Amount} damage {info.Type}" +
                      $"{(info.Attacker != null ? $" dari '{info.Attacker.name}'" : string.Empty)}, sisa {hitPoints}/{MaxHitPoints} HP.");

            if (hitPoints == 0)
            {
                Die();
                if (info.Attacker != null && info.Attacker.abilities != null && !info.Attacker.IsDead)
                {
                    info.Attacker.abilities.NotifyKill(this);
                }

                return;
            }

            if (isRegistered && LevelGrid.Instance != null)
            {
                LevelGrid.Instance.NotifyGridObjectChanged(gridPosition);
            }

            DamageResolver.AfterDamage(this, info);
        }

        /// <summary>Pulihkan HP total (tidak melebihi maksimum). Mengembalikan jumlah yang benar-benar pulih.</summary>
        public int Heal(int amount)
        {
            if (IsDead || amount <= 0)
            {
                return 0;
            }

            int before = hitPoints;
            hitPoints = Mathf.Min(MaxHitPoints, hitPoints + amount);
            int healed = hitPoints - before;
            Debug.Log($"[Unit] '{name}' pulih {healed} HP, kini {hitPoints}/{MaxHitPoints}.");
            OnAnyUnitHealed?.Invoke(this, healed);
            if (isRegistered && LevelGrid.Instance != null)
            {
                LevelGrid.Instance.NotifyGridObjectChanged(gridPosition);
            }

            return healed;
        }

        /// <summary>
        /// Buang unit tanpa "mati" (objek pasang yang habis umurnya): keluar dari grid, siaga dibatalkan,
        /// lalu dinonaktifkan & dihancurkan. Tidak memicu OnAnyUnitDied (tidak dihitung sebagai korban).
        /// </summary>
        public void Despawn()
        {
            if (isOnOverwatch && OverwatchSystem.Instance != null)
            {
                OverwatchSystem.Instance.CancelOverwatch(this);
            }

            if (isRegistered && LevelGrid.Instance != null)
            {
                UnregisterFootprint(LevelGrid.Instance);
                isRegistered = false;
            }

            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void Die()
        {
            Debug.Log($"[Unit] '{name}' tewas.");
            isOnOverwatch = false;

            // Mati di tengah jalan (mis. kena Overwatch): hentikan gerak dan tetap panggil callback,
            // supaya pemanggil (UnitActionSystem / AI) tidak menunggu selamanya.
            if (isMoving)
            {
                isMoving = false;
                isMovementPaused = false;
                Action callback = onMoveComplete;
                onMoveComplete = null;
                callback?.Invoke();
            }

            if (isRegistered && LevelGrid.Instance != null)
            {
                UnregisterFootprint(LevelGrid.Instance);
                isRegistered = false;
            }

            OnDied?.Invoke(this);
            OnAnyUnitDied?.Invoke(this);

            // Nonaktifkan (bukan Destroy) supaya nanti bisa diganti ragdoll/efek mati dari pool.
            gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------
        // Gerak
        // ------------------------------------------------------------------

        /// <summary>
        /// Pindah instan ke tile (akhir Jet Jump, dorongan Shield Bash). Occupancy grid diperbarui;
        /// notifyTileReached = true memicu Overwatch lawan seperti berjalan biasa.
        /// </summary>
        public void PlaceAt(GridPosition target, bool notifyTileReached)
        {
            LevelGrid levelGrid = LevelGrid.Instance;
            if (levelGrid == null || !levelGrid.IsValidGridPosition(target) || IsImmobile)
            {
                return; // unit berakar (boss) tidak bisa dipindah/didorong
            }

            Vector3 world = levelGrid.GetWorldPosition(target);
            transform.position = new Vector3(world.x, transform.position.y, world.z);
            if (isRegistered)
            {
                levelGrid.MoveOccupant(this, gridPosition, target);
            }

            gridPosition = target;
            if (isRegistered)
            {
                levelGrid.NotifyGridObjectChanged(target);
            }

            if (notifyTileReached)
            {
                OnAnyUnitTileReached?.Invoke(this);
            }
        }

        /// <summary>
        /// Jalan mengikuti jalur grid (path[0] = posisi sekarang). AP TIDAK dipotong di sini;
        /// pemanggil (action) yang memotong AP supaya aturan biaya ada di satu tempat.
        /// </summary>
        public void MoveAlongPath(IReadOnlyList<GridPosition> path, Action onComplete)
        {
            if (path == null || path.Count < 2)
            {
                onComplete?.Invoke();
                return;
            }

            LevelGrid levelGrid = LevelGrid.Instance;
            waypoints.Clear();
            waypointGrid.Clear();

            // Lewati index 0 (posisi saat ini).
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 world = levelGrid.GetWorldPosition(path[i]);
                waypoints.Add(new Vector3(world.x, transform.position.y, world.z));
                waypointGrid.Add(path[i]);
            }

            waypointIndex = 0;
            onMoveComplete = onComplete;
            isMoving = true;
            isMovementPaused = false;
            OnMoveStarted?.Invoke(this);
        }

        /// <summary>Hentikan sementara gerak (dipakai Overwatch saat menembak unit yang sedang lewat).</summary>
        public void PauseMovement()
        {
            if (isMoving)
            {
                isMovementPaused = true;
            }
        }

        public void ResumeMovement()
        {
            isMovementPaused = false;
        }

        private void TickMovement(float deltaTime)
        {
            // Semua waypoint sudah dicapai: selesai. Dicek di awal frame berikutnya (bukan langsung saat tiba)
            // supaya listener OnAnyUnitTileReached sempat mem-pause gerak di tile terakhir.
            if (waypointIndex >= waypoints.Count)
            {
                isMoving = false;
                Action callback = onMoveComplete;
                onMoveComplete = null;
                OnMoveFinished?.Invoke(this);
                callback?.Invoke();
                return;
            }

            Vector3 target = waypoints[waypointIndex];
            Vector3 toTarget = target - transform.position;
            float speed = definition != null ? definition.MoveSpeed : 5f;
            float step = speed * deltaTime;

            // Hadapkan unit ke arah jalan dengan Slerp eksponensial (independen frame rate).
            Vector3 flatDirection = new Vector3(toTarget.x, 0f, toTarget.z);
            if (flatDirection.sqrMagnitude > 0.0001f)
            {
                float sharpness = definition != null ? definition.TurnSharpness : 15f;
                Quaternion look = Quaternion.LookRotation(flatDirection);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, 1f - Mathf.Exp(-sharpness * deltaTime));
            }

            if (toTarget.sqrMagnitude <= step * step)
            {
                // Sampai di waypoint: tempel ke titik, update occupancy grid per tile
                // (supaya unit lain/overwatch tahu posisi real-time), lalu beri tahu listener.
                transform.position = target;
                GridPosition reached = waypointGrid[waypointIndex];
                LevelGrid.Instance.MoveOccupant(this, gridPosition, reached);
                gridPosition = reached;
                waypointIndex++;
                OnAnyUnitTileReached?.Invoke(this);
                return;
            }

            transform.position += toTarget.normalized * step;
        }
    }
}
