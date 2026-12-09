using System;
using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.InputHandling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Pengendali scene Geoscape (World Map):
    ///   - Memuat/membuat kampanye (GameSession) dan memproses hasil misi yang baru kembali dari Battle.
    ///   - Menjalankan waktu dunia (Pause / 1x / 2x) lewat GeoscapeRules.
    ///   - Membuat view node & dropship, menangani tap pemilihan node.
    ///   - Kirim dropship, pilih squad, luncurkan misi (simpan JSON → load scene Battle).
    ///   - Auto-pause saat darurat (Haven diserang) dan saat dropship tiba.
    ///   - Auto-save: tiap pergantian hari, saat pause, dan saat aplikasi masuk background (Android).
    /// HUD hanya mendengar event di sini (logika terpisah dari UI).
    /// </summary>
    public class GeoscapeManager : MonoBehaviour
    {
        public static GeoscapeManager Instance { get; private set; }

        public event Action<WorldNodeState> OnSelectedNodeChanged;
        public event Action<TimeSpeed> OnTimeSpeedChanged;
        /// <summary>Resource, roster, log, atau status node berubah → HUD refresh.</summary>
        public event Action OnStateChanged;
        public event Action<WorldNodeState> OnEmergency;
        /// <summary>Teks ringkasan (hasil misi / pemberitahuan) untuk popup.</summary>
        public event Action<string> OnNotice;

        [SerializeField] private GeoscapeConfig config;
        [SerializeField] private string battleSceneName = "Battle_Test";
        [SerializeField] private GeoscapeCamera geoCamera;
        [SerializeField] private Transform mapRoot;
        [Tooltip("Layer collider node (Default). Raycast tap hanya ke layer ini.")]
        [SerializeField] private LayerMask nodeMask = 1;

        private readonly List<WorldNodeView> nodeViews = new List<WorldNodeView>(16);
        private readonly List<int> selectedSquad = new List<int>(6);
        private GameSessionData data;
        private GeoscapeRules rules;
        private WorldNodeView selectedView;
        private TacticalInputReader input;
        private string pendingNotice;
        private bool launching;

        public GameSessionData Data => data;
        public GeoscapeConfig Config => config;
        public GeoscapeRules Rules => rules;
        public WorldNodeState SelectedNode => selectedView != null ? selectedView.State : null;
        public IReadOnlyList<int> SelectedSquad => selectedSquad;
        public TimeSpeed Speed => data != null ? data.timeSpeed : TimeSpeed.Paused;

        private void Awake()
        {
            Instance = this;
            data = GameSession.EnsureSession(config);
            rules = new GeoscapeRules(data, config);
            if (SoldierProgression.EnsurePerks(data, config) > 0)
            {
                GameSession.Save(); // migrasi save lama (sebelum Tahap 13)
            }

            rules.OnAttackStarted += HandleAttackStarted;
            rules.OnHavenDestroyed += HandleHavenDestroyed;
            rules.OnAttackRepelled += _ => OnStateChanged?.Invoke();
            rules.OnDropshipArrived += HandleDropshipArrived;
            rules.OnDayChanged += HandleDayChanged;
            rules.OnEvolutionChanged += _ => OnStateChanged?.Invoke();
            rules.OnSoldierRecovered += _ => OnStateChanged?.Invoke();
            rules.OnResourcesChanged += () => OnStateChanged?.Invoke();
            rules.OnProgressCompleted += message =>
            {
                SetSpeed(TimeSpeed.Paused);
                OnNotice?.Invoke(message);
                OnStateChanged?.Invoke();
            };

            // --- Kembali dari Battle: proses hasil misi sekali, lalu simpan.
            if (data.hasMissionResult)
            {
                pendingNotice = MissionResolver.Apply(data, config, rules, data.missionResult);
                data.hasMissionResult = false;
                data.hasPendingMission = false;
                data.missionResult = new MissionResult();
                GameSession.Save();
            }
            else if (data.hasPendingMission && TurnBasedTactics.Persistence.BattleSaveSystem.HasSaveFor(data.pendingMission.seed))
            {
                // Tahap 15: aplikasi ditutup di tengah misi, tapi ada auto-save giliran → langsung lanjutkan pertempuran.
                resumeBattle = true;
                data.Log("Melanjutkan misi dari auto-save.");
            }
            else if (data.hasPendingMission)
            {
                // Aplikasi ditutup saat misi berlangsung (tanpa hasil): misi dibatalkan, squad pulang.
                data.hasPendingMission = false;
                data.Log("Misi terakhir dibatalkan (aplikasi ditutup).");
                WorldNodeState home = data.FindBase();
                if (home != null)
                {
                    data.dropshipTargetNodeId = home.id;
                }

                GameSession.Save();
            }

            data.timeSpeed = TimeSpeed.Paused;
            RebuildDefaultSquad();
        }

        private bool resumeBattle;

        private void Start()
        {
            if (resumeBattle)
            {
                SceneManager.LoadScene(battleSceneName);
                return;
            }

            if (mapRoot == null)
            {
                mapRoot = transform;
            }

            float pitch = geoCamera != null ? geoCamera.Pitch : 58f;
            for (int i = 0; i < data.nodes.Count; i++)
            {
                nodeViews.Add(WorldNodeView.Create(data.nodes[i], mapRoot, pitch));
            }

            DropshipView.Create(data, mapRoot);

            if (geoCamera != null)
            {
                geoCamera.SetBounds(config.mapSize);
                WorldNodeState home = data.FindBase();
                geoCamera.FocusOn(home != null ? new Vector3(home.x + 25f, 0f, home.y) : Vector3.zero, true);
            }

            input = TacticalInputReader.Instance;
            if (input != null)
            {
                input.OnTap += HandleTap;
            }

            OnStateChanged?.Invoke();
            OnTimeSpeedChanged?.Invoke(data.timeSpeed);
        }

        /// <summary>Ambil (sekali) ringkasan hasil misi yang menunggu ditampilkan HUD.</summary>
        public string TakePendingNotice()
        {
            string notice = pendingNotice;
            pendingNotice = null;
            return notice;
        }

        private void OnDestroy()
        {
            if (input != null)
            {
                input.OnTap -= HandleTap;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (data.timeSpeed == TimeSpeed.Paused || launching)
            {
                return;
            }

            float multiplier = data.timeSpeed == TimeSpeed.Fast ? config.fastMultiplier : 1f;

            // unscaledDeltaTime dibatasi supaya kembali dari background tidak melompati berhari-hari sekaligus.
            float hours = Mathf.Min(Time.unscaledDeltaTime, 0.25f) * config.hoursPerSecond * multiplier;
            rules.Advance(hours);
        }

        private void OnApplicationQuit()
        {
            // Tahap 19: keluar lewat tombol Back (BackButtonRouter) → simpan juga.
            OnApplicationPause(true);
        }

        private void OnApplicationPause(bool paused)
        {
            // Android: dipanggil saat app ke background; proses bisa dibunuh setelahnya → simpan sekarang.
            if (paused && data != null && !launching)
            {
                GameSession.Save();
            }
        }

        // ------------------------------------------------------------------
        // Waktu
        // ------------------------------------------------------------------

        public void SetSpeed(TimeSpeed speed)
        {
            if (data.timeSpeed == speed)
            {
                return;
            }

            data.timeSpeed = speed;
            if (speed == TimeSpeed.Paused)
            {
                GameSession.Save();
            }

            OnTimeSpeedChanged?.Invoke(speed);
        }

        // ------------------------------------------------------------------
        // Seleksi node
        // ------------------------------------------------------------------

        private void HandleTap(Vector2 screenPosition)
        {
            if (launching || geoCamera == null || ScreenInputBlocker.IsBlocked(screenPosition))
            {
                return;
            }

            Ray ray = geoCamera.Camera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit, 1000f, nodeMask, QueryTriggerInteraction.Collide))
            {
                WorldNodeView view = hit.collider.GetComponentInParent<WorldNodeView>(); // hanya saat tap, bukan per frame
                if (view != null)
                {
                    Select(view);
                    return;
                }
            }

            Select(null);
        }

        public void SelectNode(WorldNodeState node, bool focusCamera)
        {
            for (int i = 0; i < nodeViews.Count; i++)
            {
                if (nodeViews[i].State == node)
                {
                    Select(nodeViews[i]);
                    if (focusCamera && geoCamera != null)
                    {
                        geoCamera.FocusOn(nodeViews[i].transform.position, false);
                    }

                    return;
                }
            }
        }

        private void Select(WorldNodeView view)
        {
            if (selectedView == view)
            {
                return;
            }

            if (selectedView != null)
            {
                selectedView.SetSelected(false);
            }

            selectedView = view;
            if (selectedView != null)
            {
                selectedView.SetSelected(true);
            }

            OnSelectedNodeChanged?.Invoke(SelectedNode);
        }

        // ------------------------------------------------------------------
        // Squad
        // ------------------------------------------------------------------

        /// <summary>Isi squad otomatis dengan prajurit siap tempur (level tertinggi dulu) sampai maxSquadSize.</summary>
        public void RebuildDefaultSquad()
        {
            selectedSquad.RemoveAll(id =>
            {
                SoldierRecord soldier = data.FindSoldier(id);
                return soldier == null || !soldier.IsAvailable;
            });

            for (int level = 10; level >= 1 && selectedSquad.Count < rules.MaxSquadSize; level--)
            {
                for (int i = 0; i < data.roster.Count && selectedSquad.Count < rules.MaxSquadSize; i++)
                {
                    SoldierRecord soldier = data.roster[i];
                    if (soldier.IsAvailable && soldier.level == level && !selectedSquad.Contains(soldier.id))
                    {
                        selectedSquad.Add(soldier.id);
                    }
                }
            }
        }

        /// <summary>Tambah/hapus prajurit dari squad. Mengembalikan pesan bila ditolak (null = berhasil).</summary>
        public string ToggleSquadMember(int soldierId)
        {
            if (selectedSquad.Remove(soldierId))
            {
                OnStateChanged?.Invoke();
                return null;
            }

            SoldierRecord soldier = data.FindSoldier(soldierId);
            if (soldier == null || soldier.isDead)
            {
                return "Prajurit tidak tersedia.";
            }

            if (soldier.IsInjured)
            {
                return $"{soldier.displayName} masih dirawat ({Mathf.CeilToInt(soldier.recoveryHours)} jam).";
            }

            if (selectedSquad.Count >= rules.MaxSquadSize)
            {
                return $"Squad maksimal {rules.MaxSquadSize} prajurit.";
            }

            selectedSquad.Add(soldierId);
            OnStateChanged?.Invoke();
            return null;
        }

        // ------------------------------------------------------------------
        // Dropship & misi
        // ------------------------------------------------------------------

        /// <summary>Teks tombol aksi utama untuk node terpilih (null = tidak ada aksi).</summary>
        public string GetPrimaryActionLabel(WorldNodeState node)
        {
            if (node == null || node.destroyed)
            {
                return null;
            }

            MissionType? mission = MissionResolver.GetMissionType(node);
            if (rules.IsDropshipAt(node))
            {
                return mission.HasValue ? "LUNCURKAN MISI" : null;
            }

            if (data.dropshipTargetNodeId == node.id)
            {
                return null; // sedang menuju ke sana
            }

            return mission.HasValue || node.type == WorldNodeType.PlayerBase ? "KIRIM DROPSHIP" : null;
        }

        /// <summary>Jalankan aksi utama: kirim dropship atau luncurkan misi. Mengembalikan pesan error atau null.</summary>
        public string ExecutePrimaryAction()
        {
            WorldNodeState node = SelectedNode;
            string label = GetPrimaryActionLabel(node);
            if (label == null)
            {
                return "Tidak ada aksi untuk lokasi ini.";
            }

            RebuildDefaultSquad();
            if (label == "LUNCURKAN MISI")
            {
                return LaunchMission(node);
            }

            if (node.type != WorldNodeType.PlayerBase && selectedSquad.Count == 0)
            {
                return "Tidak ada prajurit siap tempur.";
            }

            rules.SendDropship(node.id, selectedSquad);
            if (data.timeSpeed == TimeSpeed.Paused)
            {
                SetSpeed(TimeSpeed.Normal); // perjalanan butuh waktu berjalan
            }

            OnStateChanged?.Invoke();
            return null;
        }

        private string LaunchMission(WorldNodeState node)
        {
            MissionType? mission = MissionResolver.GetMissionType(node);
            if (!mission.HasValue)
            {
                return "Tidak ada misi di sini.";
            }

            if (selectedSquad.Count == 0)
            {
                return "Pilih minimal 1 prajurit (SQUAD).";
            }

            data.pendingMission = MissionResolver.BuildRequest(data, config, rules, node, mission.Value, selectedSquad);
            data.hasPendingMission = true;
            data.hasMissionResult = false;
            data.timeSpeed = TimeSpeed.Paused;
            data.Log($"Misi {MissionResolver.GetMissionName(mission.Value)} di {node.displayName} dimulai.");
            launching = true;

            // Simpan DULU, baru pindah scene (Android bisa membunuh proses saat loading).
            GameSession.Save();
            SceneManager.LoadScene(battleSceneName);
            return null;
        }

        // ------------------------------------------------------------------
        // Markas, riset, rekrut
        // ------------------------------------------------------------------

        public string BuildFacility(FacilityDefinition facility)
        {
            string error = rules.Base.TryBuild(facility);
            AfterSpend(error);
            return error;
        }

        public string StartResearch(ResearchDefinition research)
        {
            string error = rules.Research.TryStart(research);
            AfterSpend(error);
            return error;
        }

        public string Recruit()
        {
            string error = rules.Roster.TryRecruit(rules.Modifiers, out SoldierRecord recruit);
            AfterSpend(error);
            if (error == null)
            {
                RebuildDefaultSquad();
            }

            return error;
        }

        /// <summary>Dual-class (Tahap 13): pilih kelas kedua untuk prajurit.</summary>
        public string ChooseSecondaryClass(int soldierId, UnitClassDefinition secondary)
        {
            SoldierRecord soldier = data.FindSoldier(soldierId);
            string error = SoldierProgression.TryChooseSecondary(soldier, secondary, config.unitRegistry, config);
            if (error == null)
            {
                data.Log($"{soldier.displayName} mengambil kelas kedua {secondary.DisplayName}.");
            }

            AfterSpend(error);
            return error;
        }

#if UNITY_EDITOR || DEBUG
        /// <summary>Debug: tambah XP ke semua prajurit hidup (cepat menguji dual-class).</summary>
        public string DebugAddExperience(int amount)
        {
            for (int i = 0; i < data.roster.Count; i++)
            {
                if (!data.roster[i].isDead)
                {
                    data.roster[i].AddExperience(amount, config.xpPerLevel);
                }
            }

            AfterSpend(null);
            return null;
        }
#endif

        private void AfterSpend(string error)
        {
            if (error == null)
            {
                GameSession.Save();
                OnStateChanged?.Invoke();
            }
        }

        /// <summary>Debug/Editor: paksa serangan ke Haven acak yang masih aman (untuk play-test timer darurat).</summary>
        public void DebugTriggerAttack()
        {
            for (int i = 0; i < data.nodes.Count; i++)
            {
                WorldNodeState node = data.nodes[i];
                if (node.type == WorldNodeType.AlliedHaven && !node.destroyed && !node.underAttack)
                {
                    rules.StartAttack(node);
                    return;
                }
            }
        }

        /// <summary>Mulai kampanye baru (hapus save) lalu muat ulang scene.</summary>
        public void RestartCampaign()
        {
            GameSession.StartNewCampaign(config, Environment.TickCount);
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        // ------------------------------------------------------------------
        // Event aturan
        // ------------------------------------------------------------------

        private void HandleAttackStarted(WorldNodeState node)
        {
            SetSpeed(TimeSpeed.Paused);
            OnEmergency?.Invoke(node);
            OnStateChanged?.Invoke();
        }

        private void HandleHavenDestroyed(WorldNodeState node)
        {
            SetSpeed(TimeSpeed.Paused);
            OnNotice?.Invoke($"{node.displayName} jatuh ke tangan alien.\nPenduduknya hilang dan alien makin kuat.");
            OnStateChanged?.Invoke();
        }

        private void HandleDropshipArrived(WorldNodeState node)
        {
            if (MissionResolver.GetMissionType(node).HasValue)
            {
                SetSpeed(TimeSpeed.Paused);
                SelectNode(node, true);
            }

            OnStateChanged?.Invoke();
        }

        private void HandleDayChanged(int day)
        {
            GameSession.Save();
            OnStateChanged?.Invoke();
        }
    }
}
