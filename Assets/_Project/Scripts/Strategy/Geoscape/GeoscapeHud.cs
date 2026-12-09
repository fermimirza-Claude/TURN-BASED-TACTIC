using System.Collections.Generic;
using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Data;
using TurnBasedTactics.UI;
using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// HUD mobile World Map (uGUI dibangun runtime di bawah Canvas, sekali di Start):
    ///   ATAS  : resource (Material/Tech/Food) · tanggal & evolusi · tombol waktu II / 1x / 2x.
    ///   KIRI  : daftar DARURAT (Haven diserang + sisa jam) — tap untuk fokus kamera ke lokasi.
    ///   BAWAH (zona jempol): SQUAD & RISET di kiri, panel info node di tengah, tombol aksi besar di kanan
    ///         (KIRIM DROPSHIP / LUNCURKAN MISI).
    ///   Overlay: panel Squad (pilih prajurit), popup hasil misi/pemberitahuan, toast.
    ///
    /// Refresh berbasis event dari GeoscapeManager; Update hanya memperbarui tanggal & timer darurat
    /// bila angka jamnya berubah (tanpa alokasi string tiap frame).
    /// </summary>
    public class GeoscapeHud : MonoBehaviour
    {
        private static readonly Color PanelColor = new Color(0.06f, 0.09f, 0.12f, 0.88f);
        private static readonly Color ButtonColor = new Color(0.18f, 0.26f, 0.34f, 1f);
        private static readonly Color ActiveColor = new Color(0.25f, 0.6f, 0.95f, 1f);
        private static readonly Color AccentOrange = new Color(0.95f, 0.55f, 0.15f, 1f);
        private static readonly Color DangerColor = new Color(0.75f, 0.15f, 0.12f, 0.95f);
        private const int MaxEmergencies = 3;
        private const int MaxRosterEntries = 16;

        [SerializeField] private GeoscapeManager manager;

        private Font font;
        private RectTransform safeArea;
        private Text resourceText;
        private Text dateText;
        private Text logText;
        private readonly Button[] speedButtons = new Button[3];
        private readonly Button[] emergencyButtons = new Button[MaxEmergencies];
        private readonly Text[] emergencyTexts = new Text[MaxEmergencies];
        private readonly WorldNodeState[] emergencyNodes = new WorldNodeState[MaxEmergencies];
        private readonly int[] emergencyHoursShown = new int[MaxEmergencies];
        private GameObject nodePanel;
        private Text nodeTitle;
        private Text nodeInfo;
        private Button actionButton;
        private Text actionText;
        private GameObject squadPanel;
        private Text squadHeader;
        private readonly Button[] rosterButtons = new Button[MaxRosterEntries];
        private readonly Text[] rosterTexts = new Text[MaxRosterEntries];
        private readonly Image[] rosterImages = new Image[MaxRosterEntries];
        private GameObject noticePanel;
        private Text noticeText;
        private CanvasGroup toastGroup;
        private Text toastText;
        private float toastTimer;
        private int shownHour = -1;
        private float newCampaignArmedUntil;

        private void Start()
        {
            if (manager == null)
            {
                manager = GeoscapeManager.Instance;
            }

            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Build();

            manager.OnStateChanged += Refresh;
            manager.OnSelectedNodeChanged += _ => RefreshNodePanel();
            manager.OnTimeSpeedChanged += RefreshSpeed;
            manager.OnEmergency += HandleEmergency;
            manager.OnNotice += ShowNotice;

            Refresh();
            RefreshSpeed(manager.Speed);

            // Hasil misi yang tertunda (GeoscapeManager.Start bisa berjalan sebelum HUD berlangganan).
            string notice = manager.TakePendingNotice();
            if (!string.IsNullOrEmpty(notice))
            {
                ShowNotice(notice);
            }
        }

        private void Update()
        {
            GameSessionData data = manager.Data;
            int hour = Mathf.FloorToInt(data.worldHours);
            if (hour != shownHour)
            {
                shownHour = hour;
                dateText.text = $"HARI {data.Day}  {data.HourOfDay:00}:00\nEvolusi alien Lv {data.alienEvolutionLevel} · mutasi {data.alienMutations.Count}";
                RefreshEmergencies();
                if (manager.SelectedNode != null)
                {
                    RefreshNodePanel();
                }
            }

            if (toastTimer > 0f)
            {
                toastTimer -= Time.unscaledDeltaTime;
                toastGroup.alpha = Mathf.Clamp01(toastTimer / 0.4f);
            }
        }

        // ------------------------------------------------------------------
        // Refresh
        // ------------------------------------------------------------------

        private void Refresh()
        {
            GameSessionData data = manager.Data;
            ResourceWallet wallet = data.resources;
            resourceText.text = $"<color=#9fd3ff>MATERIAL</color> {wallet.materials}   <color=#c9a0ff>TECH</color> {wallet.tech}   <color=#a8f0a0>FOOD</color> {wallet.food}\n" +
                                $"Prajurit siap {data.CountAvailableSoldiers()}/{CountAlive(data)}   Haven hilang {data.havensLost}";

            StringBuilder log = new StringBuilder(256);
            int start = Mathf.Max(0, data.eventLog.Count - 4);
            for (int i = data.eventLog.Count - 1; i >= start; i--)
            {
                log.Append(data.eventLog[i]).Append('\n');
            }

            logText.text = log.ToString();
            shownHour = -1; // paksa refresh tanggal & darurat di Update berikutnya
            RefreshNodePanel();
            if (squadPanel.activeSelf)
            {
                RefreshSquadPanel();
            }

            if (listPanel.activeSelf)
            {
                RefreshListPanel();
            }
        }

        private static int CountAlive(GameSessionData data)
        {
            int count = 0;
            for (int i = 0; i < data.roster.Count; i++)
            {
                if (!data.roster[i].isDead)
                {
                    count++;
                }
            }

            return count;
        }

        private void RefreshSpeed(TimeSpeed speed)
        {
            for (int i = 0; i < speedButtons.Length; i++)
            {
                speedButtons[i].image.color = (int)speed == i ? ActiveColor : ButtonColor;
            }
        }

        private void RefreshEmergencies()
        {
            List<WorldNodeState> nodes = manager.Data.nodes;
            int slot = 0;
            for (int i = 0; i < nodes.Count && slot < MaxEmergencies; i++)
            {
                if (!nodes[i].underAttack)
                {
                    continue;
                }

                int hours = Mathf.CeilToInt(nodes[i].attackHoursLeft);
                if (emergencyNodes[slot] != nodes[i] || emergencyHoursShown[slot] != hours)
                {
                    emergencyNodes[slot] = nodes[i];
                    emergencyHoursShown[slot] = hours;
                    emergencyTexts[slot].text = $"! {nodes[i].displayName}  {hours} jam";
                }

                emergencyButtons[slot].gameObject.SetActive(true);
                slot++;
            }

            for (; slot < MaxEmergencies; slot++)
            {
                emergencyNodes[slot] = null;
                emergencyButtons[slot].gameObject.SetActive(false);
            }
        }

        private void RefreshNodePanel()
        {
            WorldNodeState node = manager.SelectedNode;
            nodePanel.SetActive(node != null);
            string action = manager.GetPrimaryActionLabel(node);
            actionButton.gameObject.SetActive(action != null);
            if (action != null)
            {
                actionText.text = action;
            }

            if (node == null)
            {
                return;
            }

            nodeTitle.text = node.displayName;
            StringBuilder info = new StringBuilder(160);
            switch (node.type)
            {
                case WorldNodeType.PlayerBase: info.Append("Markas pemain. Prajurit terluka dirawat di sini."); break;
                case WorldNodeType.AlliedHaven: info.Append("Haven sekutu · penduduk ").Append(node.population).Append(" · +Food harian"); break;
                case WorldNodeType.ScavengeSite: info.Append("Situs jarahan · Material & Tech"); break;
                default: info.Append("Sarang alien · sumber Mist (radius ").Append(Mathf.RoundToInt(node.mistRadius)).Append(')'); break;
            }

            info.Append('\n');
            MissionType? mission = MissionResolver.GetMissionType(node);
            if (node.destroyed)
            {
                info.Append("Tidak ada lagi yang bisa dilakukan di sini.");
            }
            else if (mission.HasValue)
            {
                ResourceWallet reward = manager.Config.GetReward(mission.Value);
                info.Append("Misi: <b>").Append(MissionResolver.GetMissionName(mission.Value)).Append("</b>  Hadiah: ")
                    .Append(reward.materials).Append("M ").Append(reward.tech).Append("T ").Append(reward.food).Append("F");
                if (node.underAttack)
                {
                    info.Append("\n<color=#ff6655>Hancur dalam ").Append(Mathf.CeilToInt(node.attackHoursLeft)).Append(" jam!</color>");
                }
            }

            if (manager.Rules.IsDropshipAt(node))
            {
                info.Append("\nDropship di lokasi. Squad: ").Append(manager.SelectedSquad.Count).Append(" prajurit.");
            }
            else if (manager.Data.dropshipTargetNodeId == node.id)
            {
                info.Append("\nDropship menuju ke sini (").Append(Mathf.CeilToInt(manager.Rules.GetTravelHours(node))).Append(" jam).");
            }
            else if (action != null)
            {
                info.Append("\nWaktu tempuh dropship: ").Append(Mathf.CeilToInt(manager.Rules.GetTravelHours(node))).Append(" jam.");
            }

            nodeInfo.text = info.ToString();
        }

        private void RefreshSquadPanel()
        {
            GameSessionData data = manager.Data;
            UnitRegistry registry = manager.Config.unitRegistry;
            squadHeader.text = $"SQUAD  {manager.SelectedSquad.Count}/{manager.Rules.MaxSquadSize}  (tap untuk pilih)";
            int slot = 0;
            for (int i = 0; i < data.roster.Count && slot < MaxRosterEntries; i++)
            {
                SoldierRecord soldier = data.roster[i];
                if (soldier.isDead)
                {
                    continue;
                }

                UnitDefinition definition = registry != null ? registry.Resolve(soldier.unitKey) : null;
                string className = definition != null && definition.UnitClass != null ? definition.UnitClass.DisplayName : soldier.unitKey;
                UnitClassDefinition secondary = registry != null ? registry.ResolveClass(soldier.secondaryClass) : null;
                if (secondary != null)
                {
                    className = $"{className}/{secondary.DisplayName}";
                }
                else if (SoldierProgression.CanChooseSecondary(soldier, manager.Config))
                {
                    className += " <color=#ffd24a>★</color>";
                }
                bool selected = Contains(manager.SelectedSquad, soldier.id);
                string status = soldier.IsInjured
                    ? $"<color=#ff8866>dirawat {Mathf.CeilToInt(soldier.recoveryHours)}j</color>"
                    : "<color=#9be59b>siap</color>";
                int broken = soldier.BrokenLimbCount;
                rosterTexts[slot].text = $"{(selected ? "[X]" : "[  ]")} {soldier.displayName} · {className} Lv{soldier.level}\n" +
                                         $"HP {soldier.CurrentHitPoints}/{soldier.maxHitPoints}{(broken > 0 ? $" · {broken} limb hancur" : string.Empty)} · {status} · kill {soldier.kills}\n" +
                                         $"<size=18><color=#c9b7ff>Perk: {SoldierProgression.DescribePerks(soldier, manager.Config.catalog)}</color></size>";
                rosterImages[slot].color = selected ? ActiveColor : (soldier.IsInjured ? new Color(0.3f, 0.18f, 0.16f, 1f) : ButtonColor);
                int id = soldier.id;
                rosterButtons[slot].onClick.RemoveAllListeners();
                rosterButtons[slot].onClick.AddListener(() =>
                {
                    string error = manager.ToggleSquadMember(id);
                    if (error != null)
                    {
                        ShowToast(error);
                    }

                    RefreshSquadPanel();
                });
                rosterButtons[slot].gameObject.SetActive(true);
                slot++;
            }

            for (; slot < MaxRosterEntries; slot++)
            {
                rosterButtons[slot].gameObject.SetActive(false);
            }
        }

        private static bool Contains(IReadOnlyList<int> list, int value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == value)
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------
        // Event
        // ------------------------------------------------------------------

        private void HandleEmergency(WorldNodeState node)
        {
            ShowToast($"DARURAT: {node.displayName} diserang!");
            manager.SelectNode(node, true);
            shownHour = -1;
        }

        private void ShowNotice(string message)
        {
            noticeText.text = message;
            noticePanel.SetActive(true);
        }

        public void ShowToast(string message)
        {
            toastText.text = message;
            toastGroup.alpha = 1f;
            toastTimer = 2.5f;
        }

        private void OnPrimaryAction()
        {
            string error = manager.ExecutePrimaryAction();
            if (error != null)
            {
                ShowToast(error);
            }
        }

        private void OnNewCampaign()
        {
            if (Time.unscaledTime > newCampaignArmedUntil)
            {
                newCampaignArmedUntil = Time.unscaledTime + 3f;
                ShowToast("Tap BARU sekali lagi untuk menghapus save & mulai kampanye baru.");
                return;
            }

            manager.RestartCampaign();
        }

        // ------------------------------------------------------------------
        // Pembangunan UI (sekali)
        // ------------------------------------------------------------------

        private void Build()
        {
            safeArea = NewRect("SafeArea", transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();

            // --- Bar atas
            RectTransform top = Panel("TopBar", safeArea, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 120f), PanelColor);
            resourceText = Label("Resources", top, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(-24f, 0f), 30, TextAnchor.MiddleLeft);
            dateText = Label("Date", top, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(40f, 0f), new Vector2(420f, 0f), 30, TextAnchor.MiddleCenter);
            string[] speedLabels = { "II", "1x", "2x" };
            for (int i = 0; i < speedButtons.Length; i++)
            {
                TimeSpeed speed = (TimeSpeed)i;
                speedButtons[i] = Button($"Speed{i}", top, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-210f - (2 - i) * 135f, 0f), new Vector2(125f, 96f), ButtonColor, speedLabels[i], 38, out _);
                speedButtons[i].onClick.AddListener(() => manager.SetSpeed(speed));
            }

            Button newGame = Button("NewCampaign", top, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-70f, 0f), new Vector2(120f, 96f), new Color(0.35f, 0.18f, 0.18f, 1f), "BARU", 26, out _);
            newGame.onClick.AddListener(OnNewCampaign);

            // --- Darurat (kiri, di bawah bar atas)
            for (int i = 0; i < MaxEmergencies; i++)
            {
                emergencyButtons[i] = Button($"Emergency{i}", safeArea, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(300f, -180f - i * 92f), new Vector2(560f, 82f), DangerColor, string.Empty, 30, out emergencyTexts[i]);
                int index = i;
                emergencyButtons[i].onClick.AddListener(() =>
                {
                    if (emergencyNodes[index] != null)
                    {
                        manager.SelectNode(emergencyNodes[index], true);
                    }
                });
                emergencyButtons[i].gameObject.SetActive(false);
            }

            // --- Log kejadian (kanan atas, tidak menghalangi tap: raycastTarget off)
            logText = Label("Log", safeArea, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -140f), new Vector2(640f, 170f), 22, TextAnchor.UpperRight);
            logText.color = new Color(1f, 1f, 1f, 0.8f);

            // --- Bawah kiri: SQUAD & RISET
            Button squad = Button("SquadButton", safeArea, Vector2.zero, Vector2.zero, new Vector2(140f, 90f), new Vector2(240f, 140f), ButtonColor, "SQUAD", 38, out _);
            squad.onClick.AddListener(() =>
            {
                squadPanel.SetActive(true);
                RefreshSquadPanel();
            });
            Button research = Button("ResearchButton", safeArea, Vector2.zero, Vector2.zero, new Vector2(400f, 90f), new Vector2(240f, 140f), ButtonColor, "RISET", 38, out _);
            research.onClick.AddListener(() => OpenList(ListMode.Research));
            Button baseButton = Button("BaseButton", safeArea, Vector2.zero, Vector2.zero, new Vector2(140f, 250f), new Vector2(240f, 100f), ButtonColor, "MARKAS", 34, out _);
            baseButton.onClick.AddListener(() => OpenList(ListMode.Base));

            // --- Bawah tengah: info node
            RectTransform node = Panel("NodePanel", safeArea, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(40f, 20f), new Vector2(820f, 230f), PanelColor);
            nodePanel = node.gameObject;
            nodeTitle = Label("Title", node, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(-40f, 50f), 36, TextAnchor.UpperLeft);
            nodeTitle.fontStyle = FontStyle.Bold;
            nodeInfo = Label("Info", node, Vector2.zero, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -25f), new Vector2(-40f, -70f), 26, TextAnchor.UpperLeft);

            // --- Bawah kanan: aksi utama (paling mudah dijangkau jempol kanan)
            actionButton = Button("PrimaryAction", safeArea, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-220f, 100f), new Vector2(400f, 160f), AccentOrange, "AKSI", 38, out actionText);
            actionButton.onClick.AddListener(OnPrimaryAction);

#if UNITY_EDITOR || DEBUG
            Button debugAttack = Button("DebugAttack", safeArea, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-110f, 250f), new Vector2(180f, 80f), new Color(0.4f, 0.1f, 0.1f, 1f), "DEBUG\nSERANG", 22, out _);
            debugAttack.onClick.AddListener(() => manager.DebugTriggerAttack());
#endif

            BuildSquadPanel();
            BuildListPanel();
            BuildNoticePanel();

            // --- Toast
            RectTransform toast = Panel("Toast", safeArea, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1000f, 90f), new Color(0f, 0f, 0f, 0.75f));
            toast.GetComponent<Image>().raycastTarget = false;
            toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
            toastGroup.blocksRaycasts = false;
            toastGroup.alpha = 0f;
            toastText = Label("Text", toast, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-30f, 0f), 30, TextAnchor.MiddleCenter);
        }

        private void BuildSquadPanel()
        {
            RectTransform dim = Panel("SquadPanel", safeArea, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.8f));
            squadPanel = dim.gameObject;
            squadHeader = Label("Header", dim, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(1400f, 60f), 40, TextAnchor.MiddleCenter);

            // 2 kolom x 8 baris; tombol tinggi 96 px (target sentuh nyaman).
            for (int i = 0; i < MaxRosterEntries; i++)
            {
                int column = i % 2;
                int row = i / 2;
                Vector2 position = new Vector2(column == 0 ? -370f : 370f, -130f - row * 104f);
                rosterButtons[i] = Button($"Soldier{i}", dim, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), position, new Vector2(720f, 96f), ButtonColor, string.Empty, 24, out rosterTexts[i]);
                rosterTexts[i].alignment = TextAnchor.MiddleLeft;
                rosterImages[i] = rosterButtons[i].image;
            }

            // Tahap 13: LATIH = dual-class (prajurit Lv4+ bertanda ★ memilih kelas kedua).
            Button training = Button("Training", dim, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(220f, 100f), new Vector2(400f, 140f), ButtonColor, "LATIH", 38, out _);
            training.onClick.AddListener(() =>
            {
                squadPanel.SetActive(false);
                OpenList(ListMode.Training);
            });

            Button close = Button("Close", dim, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-220f, 100f), new Vector2(400f, 140f), AccentOrange, "SELESAI", 38, out _);
            close.onClick.AddListener(() =>
            {
                squadPanel.SetActive(false);
                RefreshNodePanel();
            });
            squadPanel.AddComponent<BackClosable>().SetCloseButton(close); // Back Android = SELESAI
            squadPanel.SetActive(false);
        }

        // ------------------------------------------------------------------
        // Panel daftar: MARKAS (fasilitas + rekrut) dan RISET
        // ------------------------------------------------------------------

        private enum ListMode
        {
            Base,
            Research,
            Training,
            ClassPick
        }

        /// <summary>Prajurit yang sedang memilih kelas kedua (mode ClassPick).</summary>
        private int pickSoldierId = -1;

        private const int MaxListRows = 9;
        private GameObject listPanel;
        private Text listHeader;
        private readonly Button[] listButtons = new Button[MaxListRows];
        private readonly Text[] listTexts = new Text[MaxListRows];
        private ListMode listMode;

        private void OpenList(ListMode mode)
        {
            listMode = mode;
            listPanel.SetActive(true);
            RefreshListPanel();
        }

        private void BuildListPanel()
        {
            RectTransform dim = Panel("ListPanel", safeArea, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.82f));
            listPanel = dim.gameObject;
            listHeader = Label("Header", dim, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(1500f, 90f), 32, TextAnchor.MiddleCenter);
            for (int i = 0; i < MaxListRows; i++)
            {
                listButtons[i] = Button($"Row{i}", dim, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-120f, -150f - i * 92f), new Vector2(1300f, 84f), ButtonColor, string.Empty, 24, out listTexts[i]);
                listTexts[i].alignment = TextAnchor.MiddleLeft;
            }

            Button close = Button("Close", dim, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-220f, 100f), new Vector2(400f, 140f), AccentOrange, "TUTUP", 38, out _);
            close.onClick.AddListener(() => listPanel.SetActive(false));
            listPanel.AddComponent<BackClosable>().SetCloseButton(close); // Back Android = TUTUP
            listPanel.SetActive(false);
        }

        private void RefreshListPanel()
        {
            StrategyCatalog catalog = manager.Config.catalog;
            GeoscapeRules rules = manager.Rules;
            int row = 0;
            if (listMode == ListMode.Base)
            {
                FacilityState construction = rules.Base.GetConstruction();
                listHeader.text = "MARKAS  ·  " + (construction != null
                    ? $"Sedang dibangun: {catalog.FindFacility(construction.key)?.displayName} ({Mathf.CeilToInt(construction.buildHoursLeft)} jam)"
                    : "Tidak ada pembangunan. Tap fasilitas untuk membangun / naik level.");

                SetRow(row++, $"<b>REKRUT PRAJURIT</b>  ·  biaya {manager.Config.recruitCost}  ·  roster {manager.Data.CountAliveSoldiers()}/{rules.Roster.GetCapacity(rules.Modifiers)}",
                    true, () => manager.Recruit());

                for (int i = 0; catalog != null && i < catalog.facilities.Length && row < MaxListRows; i++)
                {
                    FacilityDefinition facility = catalog.facilities[i];
                    int level = rules.Base.GetLevel(facility);
                    bool maxed = level >= facility.maxLevel;
                    string state = maxed ? "<color=#9be59b>MAKS</color>"
                        : $"bangun Lv{level + 1}: {facility.GetCost(level)} · {Mathf.CeilToInt(facility.GetBuildHours(level))} jam";
                    SetRow(row++, $"<b>{facility.displayName}</b> Lv{level}/{facility.maxLevel}  ·  {state}\n<size=20>{facility.description}</size>",
                        !maxed, () => manager.BuildFacility(facility));
                }
            }
            else if (listMode == ListMode.Training)
            {
                row = RefreshTrainingRows(row);
            }
            else if (listMode == ListMode.ClassPick)
            {
                row = RefreshClassPickRows(row);
            }
            else
            {
                // Baris intel alien (tidak bisa ditekan): profil taktik pemain & mutasi aktif.
                SetRow(row++, $"<b>INTEL ALIEN</b>  ·  mutasi: {rules.Evolution.DescribeMutations()}\n<size=20>Taktik kamu yang dipelajari alien: {AlienEvolutionManager.Describe(manager.Data.tacticProfile)}</size>",
                    false, () => null);

                ResearchDefinition active = rules.Research.Active;
                listHeader.text = "RISET  ·  " + (active != null
                    ? $"Aktif: {active.displayName} ({Mathf.CeilToInt(manager.Data.activeResearchHoursLeft)} jam)"
                    : $"Tidak ada riset aktif. Tech: {manager.Data.resources.tech}");

                for (int i = 0; catalog != null && i < catalog.research.Length && row < MaxListRows; i++)
                {
                    ResearchDefinition research = catalog.research[i];
                    bool done = rules.Research.IsCompleted(research);
                    bool available = rules.Research.IsAvailable(research);
                    string state = done ? "<color=#9be59b>SELESAI</color>"
                        : research == active ? "<color=#9fd3ff>BERJALAN</color>"
                        : available ? $"{research.techCost} Tech · {Mathf.CeilToInt(research.hours)} jam"
                        : $"<color=#ff8866>butuh {research.prerequisite.displayName}</color>";
                    SetRow(row++, $"<b>{research.displayName}</b>  ·  {state}\n<size=20>{research.description}</size>",
                        available && research != active, () => manager.StartResearch(research));
                }
            }

            for (; row < MaxListRows; row++)
            {
                listButtons[row].gameObject.SetActive(false);
            }
        }

        /// <summary>Mode LATIH: daftar prajurit yang bisa/sudah dual-class.</summary>
        private int RefreshTrainingRows(int row)
        {
            GeoscapeConfig config = manager.Config;
            UnitRegistry registry = config.unitRegistry;
            listHeader.text = $"LATIH  ·  Prajurit Lv{config.dualClassLevel}+ bisa mengambil KELAS KEDUA (skill terbuka bertahap per level).";

#if UNITY_EDITOR || DEBUG
            SetRow(row++, "<b>DEBUG: +100 XP semua prajurit</b>", true, () => manager.DebugAddExperience(config.xpPerLevel));
#endif

            int shown = 0;
            List<SoldierRecord> roster = manager.Data.roster;
            // Dua lintasan: yang bisa memilih dulu (aksi), lalu yang sudah dual-class (info).
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < roster.Count && row < MaxListRows; i++)
                {
                    SoldierRecord soldier = roster[i];
                    bool canChoose = SoldierProgression.CanChooseSecondary(soldier, config);
                    if (soldier.isDead || (pass == 0 && !canChoose) || (pass == 1 && !soldier.HasSecondaryClass))
                    {
                        continue;
                    }

                    UnitClassDefinition primary = SoldierProgression.GetPrimaryClass(soldier, registry);
                    string primaryName = primary != null ? primary.DisplayName : soldier.unitKey;
                    string perks = SoldierProgression.DescribePerks(soldier, config.catalog);
                    if (canChoose)
                    {
                        int id = soldier.id;
                        SetRow(row++, $"<b>{soldier.displayName}</b> · {primaryName} Lv{soldier.level}  ·  <color=#ffd24a>★ PILIH KELAS KEDUA</color>\n<size=20>Perk: {perks}</size>",
                            true, () =>
                            {
                                pickSoldierId = id;
                                listMode = ListMode.ClassPick;
                                return null;
                            });
                    }
                    else
                    {
                        UnitClassDefinition secondary = registry != null ? registry.ResolveClass(soldier.secondaryClass) : null;
                        SetRow(row++, $"<b>{soldier.displayName}</b> · {primaryName}/{(secondary != null ? secondary.DisplayName : soldier.secondaryClass)} Lv{soldier.level}  ·  " +
                                      $"level kelas kedua {SoldierProgression.GetSecondaryLevel(soldier, config)}\n<size=20>Perk: {perks}</size>", false, () => null);
                    }

                    shown++;
                }
            }

            if (shown == 0 && row < MaxListRows)
            {
                SetRow(row++, $"Belum ada prajurit Lv{config.dualClassLevel}. Naikkan level lewat misi (XP menang, kill).", false, () => null);
            }

            return row;
        }

        /// <summary>Mode pilih kelas kedua: 9 kelas selain kelas utama, beserta skill-nya.</summary>
        private int RefreshClassPickRows(int row)
        {
            GeoscapeConfig config = manager.Config;
            UnitRegistry registry = config.unitRegistry;
            SoldierRecord soldier = manager.Data.FindSoldier(pickSoldierId);
            if (soldier == null || registry == null || !SoldierProgression.CanChooseSecondary(soldier, config))
            {
                listMode = ListMode.Training;
                return RefreshTrainingRows(row);
            }

            UnitClassDefinition primary = SoldierProgression.GetPrimaryClass(soldier, registry);
            listHeader.text = $"KELAS KEDUA untuk {soldier.displayName} ({(primary != null ? primary.DisplayName : "?")} Lv{soldier.level}) · tap kelas · TUTUP = batal";
            IReadOnlyList<UnitDefinition> classes = registry.RecruitableClasses;
            for (int i = 0; i < classes.Count && row < MaxListRows; i++)
            {
                UnitClassDefinition option = classes[i] != null ? classes[i].UnitClass : null;
                if (option == null || option == primary)
                {
                    continue;
                }

                SetRow(row++, $"<b>{option.DisplayName}</b> ({option.RoleName})  ·  <size=20>{DescribeSkills(option)}</size>", true, () =>
                {
                    string error = manager.ChooseSecondaryClass(soldier.id, option);
                    if (error == null)
                    {
                        listMode = ListMode.Training;
                        return $"{soldier.displayName} sekarang {primary?.DisplayName}/{option.DisplayName}!";
                    }

                    return error;
                });
            }

            return row;
        }

        private readonly StringBuilder skillBuilder = new StringBuilder(96);

        private string DescribeSkills(UnitClassDefinition unitClass)
        {
            skillBuilder.Clear();
            SkillTreeNode[] tree = unitClass.SkillTree;
            for (int i = 0; i < tree.Length; i++)
            {
                if (tree[i].ability != null)
                {
                    skillBuilder.Append(skillBuilder.Length > 0 ? ", " : string.Empty).Append(tree[i].ability.DisplayName);
                }
            }

            return skillBuilder.ToString();
        }

        private void SetRow(int row, string text, bool interactable, System.Func<string> action)
        {
            listButtons[row].gameObject.SetActive(true);
            listTexts[row].text = text;
            listButtons[row].image.color = interactable ? ButtonColor : new Color(0.12f, 0.15f, 0.18f, 1f);
            listButtons[row].onClick.RemoveAllListeners();
            listButtons[row].onClick.AddListener(() =>
            {
                string error = interactable ? action() : "Tidak tersedia.";
                ShowToast(error ?? "OK!");
                RefreshListPanel();
            });
        }

        private void BuildNoticePanel()
        {
            RectTransform dim = Panel("NoticePanel", safeArea, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.7f));
            noticePanel = dim.gameObject;
            RectTransform box = Panel("Box", dim, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1200f, 640f), PanelColor);
            noticeText = Label("Text", box, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, 50f), new Vector2(-60f, -140f), 32, TextAnchor.UpperLeft);
            noticeText.verticalOverflow = VerticalWrapMode.Overflow;
            noticeText.resizeTextForBestFit = true;
            noticeText.resizeTextMinSize = 18;
            noticeText.resizeTextMaxSize = 32;
            Button ok = Button("Ok", box, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 80f), new Vector2(360f, 120f), AccentOrange, "OK", 40, out _);
            ok.onClick.AddListener(() => noticePanel.SetActive(false));
            noticePanel.AddComponent<BackClosable>().SetCloseButton(ok); // Back Android = OK
            noticePanel.SetActive(false);
        }

        // ------------------------------------------------------------------
        // Helper uGUI
        // ------------------------------------------------------------------

        private static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static RectTransform Panel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size, Color color)
        {
            RectTransform rect = NewRect(name, parent, anchorMin, anchorMax, pivot, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return rect;
        }

        private Text Label(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size, int fontSize, TextAnchor alignment)
        {
            RectTransform rect = NewRect(name, parent, anchorMin, anchorMax, pivot, position, size);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = Color.white;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private Button Button(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size, Color color, string label, int fontSize, out Text labelText)
        {
            RectTransform rect = Panel(name, parent, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), position, size, color);
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            labelText = Label("Label", rect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-16f, -8f), fontSize, TextAnchor.MiddleCenter);
            labelText.text = label;
            TouchTargets.Ensure(rect); // Tahap 19: area sentuh minimal ±48dp
            return button;
        }
    }
}
