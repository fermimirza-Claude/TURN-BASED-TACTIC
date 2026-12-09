using System.Collections.Generic;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Tampilan unit yang terpisah dari logika (Unit/UnitLimbs tidak tahu soal model):
    ///  - Memasang model FBX (bila ada) atau memakai primitive prototipe.
    ///  - Membuat/mencari socket Head/Back/Weapon/Legs lalu menempel helm, ransel, senjata, dan bagian mutasi alien.
    ///  - Menerapkan baris palet kelas (atlas 256x256).
    ///  - Mendengar event limb: bagian tubuh hancur → mesh disembunyikan + efek partikel (pool); disembuhkan → tampil lagi.
    /// Semua kerja berat terjadi sekali di Start; tidak ada Update. Ditambahkan UnitFactory bila UnitDefinition punya profil.
    /// </summary>
    [DisallowMultipleComponent]
    public class UnitVisualController : MonoBehaviour
    {
        [SerializeField] private UnitVisualProfile profile;

        [Header("Warna efek bagian tubuh hancur")]
        [SerializeField] private Color soldierBreakColor = new Color(1f, 0.55f, 0.15f);
        [SerializeField] private Color alienBreakColor = new Color(0.55f, 0.95f, 0.2f);

        private readonly Renderer[] limbRenderers = new Renderer[BodyPartTypes.Count];
        private readonly Transform[] sockets = new Transform[VisualSockets.Count];
        private readonly List<GameObject> mutationVisuals = new List<GameObject>(2);
        private readonly List<PassiveAbilityDefinition> attachedMutations = new List<PassiveAbilityDefinition>(2);

        private Unit unit;
        private UnitLimbs limbs;
        private UnitAbilities abilities;
        private GameObject model;
        private GameObject helmet;
        private GameObject weapon;
        private GameObject backpack;
        private int paletteRow;
        private bool built;

        public UnitVisualProfile Profile => profile;
        public bool HasModel => model != null;
        public GameObject Helmet => helmet;
        public Transform GetSocket(VisualSocket socket) => sockets[(int)socket];

        /// <summary>Diisi UnitFactory sebelum objek diaktifkan.</summary>
        public void Configure(UnitVisualProfile visualProfile)
        {
            profile = visualProfile;
        }

        private void Start()
        {
            unit = GetComponent<Unit>();
            if (profile == null || unit == null)
            {
                enabled = false;
                return;
            }

            limbs = unit.Limbs;
            abilities = unit.Abilities;
            paletteRow = profile.Palette != null
                ? profile.Palette.GetRow(unit.Definition != null ? unit.Definition.UnitClass : null, unit.IsEnemy)
                : ClassPalette.NeutralRow;

            ApplyBodyScale();
            BuildModel();
            BuildSockets();
            AttachAccessories();
            RefreshMutations();

            // Polesan akhir: idle breathing prosedural (fase acak per unit). Hanya untuk model FBX (bukan primitive).
            if (model != null)
            {
                IdleBreathing.Setup(gameObject, unit,
                    FindDeep(model.transform, "Limb_Torso"), FindDeep(model.transform, "Limb_Head"),
                    FindDeep(model.transform, "Limb_ArmL"), FindDeep(model.transform, "Limb_ArmR"),
                    sockets[(int)VisualSocket.Head], sockets[(int)VisualSocket.Back], sockets[(int)VisualSocket.Weapon]);
            }

            // Tahap 20: rim light per tim (setelah palet diterapkan, karena palet mengenali material lewat atlasnya).
            UnitRimStyle.Apply(gameObject, unit.IsEnemy);

            UnitLimbs.OnAnyLimbDisabled += HandleLimbDisabled;
            UnitLimbs.OnAnyLimbsHealed += HandleLimbsHealed;
            if (abilities != null)
            {
                abilities.OnPassiveAdded += HandlePassiveAdded;
            }

            VfxPool.Instance.Prewarm(profile.LimbBreakVfx, 3);
            built = true;

            // Unit dari auto-save bisa mulai dengan limb yang sudah hancur.
            HandleLimbsHealed(limbs);
        }

        private void OnDestroy()
        {
            if (!built)
            {
                return;
            }

            UnitLimbs.OnAnyLimbDisabled -= HandleLimbDisabled;
            UnitLimbs.OnAnyLimbsHealed -= HandleLimbsHealed;
            if (abilities != null)
            {
                abilities.OnPassiveAdded -= HandlePassiveAdded;
            }
        }

        // ------------------------------------------------------------------
        // Pembangunan
        // ------------------------------------------------------------------

        private void BuildModel()
        {
            BodyPart[] hitboxes = GetComponentsInChildren<BodyPart>(true);

            if (profile.ModelPrefab == null)
            {
                // Mode prototipe: renderer hitbox primitive = renderer limb.
                for (int i = 0; i < hitboxes.Length; i++)
                {
                    limbRenderers[(int)hitboxes[i].PartType] = hitboxes[i].GetComponent<Renderer>();
                }

                return;
            }

            // Kaki model di origin; pivot unit di tengah badan (y = +1 m dari lantai).
            model = Instantiate(profile.ModelPrefab, transform);
            model.name = "Model";
            model.transform.localPosition = new Vector3(0f, -1f, 0f);
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * profile.VisualScale; // poros model di kaki → kaki tetap di lantai
            PrepareAttachment(model);

            for (int i = 0; i < BodyPartTypes.Count; i++)
            {
                string meshName = profile.GetLimbMeshName((BodyPartType)i);
                Transform found = string.IsNullOrEmpty(meshName) ? null : FindDeep(model.transform, meshName);
                limbRenderers[i] = found != null ? found.GetComponent<Renderer>() : null;
            }

            // Hitbox tetap ada untuk raycast/proyektil, tapi tidak digambar.
            for (int i = 0; i < hitboxes.Length; i++)
            {
                Renderer hitboxRenderer = hitboxes[i].GetComponent<Renderer>();
                if (hitboxRenderer != null)
                {
                    hitboxRenderer.enabled = false;
                }
            }
        }

        /// <summary>
        /// Tahap 20: perbesar hitbox (child "Body") dengan poros di KAKI, bukan di pivot unit (tengah badan, y = +1 m).
        /// Skala s di sekitar pivot memindahkan kaki dari y = -1 ke y = -s; geser Body naik (s - 1) supaya kaki
        /// kembali ke y = -1 (lantai):  y_kaki = -1·s + (s - 1) = -1.
        /// Hitbox ikut diskalakan agar free-aim tetap kena di tempat yang terlihat (model & hitbox sama besar).
        /// </summary>
        private void ApplyBodyScale()
        {
            float scale = profile.VisualScale;
            Transform body = transform.Find("Body");
            if (body == null || Mathf.Approximately(scale, 1f))
            {
                return;
            }

            body.localScale = Vector3.one * scale;
            body.localPosition = new Vector3(0f, scale - 1f, 0f);
        }

        private void BuildSockets()
        {
            Transform placeholderParent = transform.Find("Body");
            if (placeholderParent == null)
            {
                placeholderParent = transform;
            }

            for (int i = 0; i < VisualSockets.Count; i++)
            {
                VisualSocket socket = (VisualSocket)i;
                Transform found = null;
                if (model != null)
                {
                    found = FindDeep(model.transform, VisualSockets.SocketName(socket));
                    if (found == null)
                    {
                        found = FindDeep(model.transform, VisualSockets.MixamoBoneName(socket));
                    }
                }

                if (found == null)
                {
                    GameObject placeholder = new GameObject(VisualSockets.SocketName(socket));
                    placeholder.transform.SetParent(placeholderParent, false);
                    placeholder.transform.localPosition = profile.GetPlaceholderSocketPosition(socket);
                    found = placeholder.transform;
                }

                sockets[i] = found;
            }
        }

        private void AttachAccessories()
        {
            // Pilihan deterministik dari nama unit: prajurit yang sama selalu memakai helm/ransel yang sama
            // di setiap misi tanpa perlu menyimpan pilihan di save.
            uint seed = StableHash(unit.name);
            // Tahap 17d: kelas dengan kit khas memakai helm/ransel kelasnya; slot kosong jatuh ke pilihan acak.
            GameObject helmetPrefab = Pick(profile.Helmets, seed);
            GameObject backpackPrefab = Pick(profile.Backpacks, seed / 7u);
            UnitClassDefinition unitClass = unit.Definition != null ? unit.Definition.UnitClass : null;
            if (profile.TryGetClassKit(unitClass, out ClassVisualKit kit))
            {
                if (kit.helmet != null) helmetPrefab = kit.helmet;
                if (kit.backpack != null) backpackPrefab = kit.backpack;
            }

            helmet = Attach(helmetPrefab, VisualSocket.Head, Vector3.zero, Vector3.zero);
            backpack = Attach(backpackPrefab, VisualSocket.Back, Vector3.zero, Vector3.zero);

            WeaponDefinition weaponDefinition = unit.Definition != null ? unit.Definition.PrimaryWeapon : null;
            if (weaponDefinition != null && !unit.Definition.IsDeployable)
            {
                weapon = Attach(profile.GetWeaponPrefab(weaponDefinition), VisualSocket.Weapon, Vector3.zero, Vector3.zero);
            }
        }

        private void RefreshMutations()
        {
            if (abilities == null)
            {
                return;
            }

            IReadOnlyList<PassiveAbilityDefinition> passives = abilities.Passives;
            for (int i = 0; i < passives.Count; i++)
            {
                TryAttachMutation(passives[i]);
            }
        }

        private void HandlePassiveAdded(PassiveAbilityDefinition passive)
        {
            TryAttachMutation(passive);
            if (built)
            {
                UnitRimStyle.Apply(gameObject, unit.IsEnemy); // mutasi baru ikut rim (idempoten untuk yang lama)
            }
        }

        private void TryAttachMutation(PassiveAbilityDefinition passive)
        {
            if (!(passive is MutationPassive) || attachedMutations.Contains(passive))
            {
                return;
            }

            MutationVisual[] visuals = profile.Mutations;
            for (int i = 0; i < visuals.Length; i++)
            {
                if (visuals[i].mutation != passive || visuals[i].prefab == null)
                {
                    continue;
                }

                GameObject attached = Attach(visuals[i].prefab, visuals[i].socket, visuals[i].localPosition, visuals[i].localEulerAngles);
                if (attached != null)
                {
                    mutationVisuals.Add(attached);
                    attachedMutations.Add(passive);
                }
            }
        }

        private GameObject Attach(GameObject prefab, VisualSocket socket, Vector3 localPosition, Vector3 localEuler)
        {
            if (prefab == null)
            {
                return null;
            }

            GameObject instance = Instantiate(prefab, sockets[(int)socket]);
            instance.transform.localPosition = localPosition;
            instance.transform.localRotation = Quaternion.Euler(localEuler);
            PrepareAttachment(instance);
            return instance;
        }

        /// <summary>Hapus collider (tidak boleh menghalangi peluru/tap), samakan layer, terapkan palet.</summary>
        private void PrepareAttachment(GameObject root)
        {
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Destroy(colliders[i]);
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].gameObject.layer = gameObject.layer;
                PaletteMaterialCache.Apply(renderers[i], profile.Palette, paletteRow);
            }
        }

#if UNITY_EDITOR || DEBUG
        // ------------------------------------------------------------------
        // Uji socket (Editor/Development) — dipanggil DebugTurnHud:
        //   H = helm berikutnya, J = ransel berikutnya, K = senjata berikutnya (unit terpilih),
        //   M = tampil/sembunyikan penanda sumbu di semua socket semua unit.
        // Penanda: batang merah = +X (kanan), hijau = +Y (atas), biru = +Z (depan). Aksesori menempel di titik
        // pusat penanda dengan rotasi lokal 0 → kalau batang biru tidak menunjuk ke depan unit, rotasi socket di
        // Blender salah (lihat Docs/BlenderToUnity_Guide.md).
        // ------------------------------------------------------------------

        private static readonly List<GameObject> DebugPrefabs = new List<GameObject>(8);
        private static Material[] debugAxisMaterials;
        private readonly GameObject[] debugMarkers = new GameObject[VisualSockets.Count];
        private readonly int[] debugIndex = new int[VisualSockets.Count];

        /// <summary>Ganti aksesori di socket ke pilihan berikutnya dari profil. Mengembalikan nama prefab baru.</summary>
        public string DebugCycleAccessory(VisualSocket socket)
        {
            if (!built)
            {
                return null;
            }

            DebugPrefabs.Clear();
            switch (socket)
            {
                case VisualSocket.Head:
                    DebugPrefabs.AddRange(profile.Helmets);
                    break;
                case VisualSocket.Back:
                    DebugPrefabs.AddRange(profile.Backpacks);
                    break;
                case VisualSocket.Weapon:
                    profile.CollectWeaponPrefabs(DebugPrefabs);
                    break;
                default:
                    return null;
            }

            DebugPrefabs.RemoveAll(prefab => prefab == null);
            if (DebugPrefabs.Count == 0)
            {
                return null;
            }

            int index = debugIndex[(int)socket] = (debugIndex[(int)socket] + 1) % DebugPrefabs.Count;
            GameObject next = Attach(DebugPrefabs[index], socket, Vector3.zero, Vector3.zero);
            switch (socket)
            {
                case VisualSocket.Head:
                    if (helmet != null) Destroy(helmet);
                    helmet = next;
                    break;
                case VisualSocket.Back:
                    if (backpack != null) Destroy(backpack);
                    backpack = next;
                    break;
                default:
                    if (weapon != null) Destroy(weapon);
                    weapon = next;
                    break;
            }

            return DebugPrefabs[index].name;
        }

        /// <summary>Tampilkan/sembunyikan penanda sumbu XYZ di keempat socket.</summary>
        public void DebugSetSocketMarkers(bool visible)
        {
            if (!built)
            {
                return;
            }

            for (int i = 0; i < VisualSockets.Count; i++)
            {
                if (visible && debugMarkers[i] == null && sockets[i] != null)
                {
                    debugMarkers[i] = CreateAxisMarker(sockets[i]);
                }

                if (debugMarkers[i] != null)
                {
                    debugMarkers[i].SetActive(visible);
                }
            }
        }

        private GameObject CreateAxisMarker(Transform socket)
        {
            if (debugAxisMaterials == null)
            {
                debugAxisMaterials = new[]
                {
                    RenderShaders.CreateLit(new Color(1f, 0.2f, 0.2f), "SocketAxisX"),
                    RenderShaders.CreateLit(new Color(0.2f, 1f, 0.3f), "SocketAxisY"),
                    RenderShaders.CreateLit(new Color(0.25f, 0.45f, 1f), "SocketAxisZ")
                };
            }

            GameObject root = new GameObject("SocketMarker");
            root.transform.SetParent(socket, false);
            const float length = 0.3f;
            const float thickness = 0.025f;
            Vector3[] scales = { new Vector3(length, thickness, thickness), new Vector3(thickness, length, thickness), new Vector3(thickness, thickness, length) };
            for (int axis = 0; axis < 3; axis++)
            {
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(bar.GetComponent<Collider>());
                bar.transform.SetParent(root.transform, false);
                bar.transform.localScale = scales[axis];
                Vector3 offset = Vector3.zero;
                offset[axis] = length * 0.5f; // batang mulai dari titik socket ke arah sumbu positif
                bar.transform.localPosition = offset;
                bar.GetComponent<Renderer>().sharedMaterial = debugAxisMaterials[axis];
            }

            GameObject center = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(center.GetComponent<Collider>());
            center.transform.SetParent(root.transform, false);
            center.transform.localScale = Vector3.one * 0.07f;
            center.GetComponent<Renderer>().sharedMaterial = debugAxisMaterials[1];
            return root;
        }
#endif

        // ------------------------------------------------------------------
        // Event limb
        // ------------------------------------------------------------------

        private void HandleLimbDisabled(UnitLimbs source, BodyPartType type)
        {
            if (source != limbs)
            {
                return;
            }

            Renderer limbRenderer = limbRenderers[(int)type];
            Vector3 position = limbRenderer != null ? limbRenderer.bounds.center : transform.position;
            VfxPool.Instance.Play(profile.LimbBreakVfx, position, unit.IsEnemy ? alienBreakColor : soldierBreakColor);
            SetLimbVisible(type, false);
        }

        private void HandleLimbsHealed(UnitLimbs source)
        {
            if (source != limbs || limbs == null)
            {
                return;
            }

            for (int i = 0; i < BodyPartTypes.Count; i++)
            {
                BodyPartType type = (BodyPartType)i;
                SetLimbVisible(type, !limbs.IsDisabled(type));
            }
        }

        /// <summary>
        /// Mode model: mesh limb (dan aksesori yang menempel padanya) disembunyikan. Mode primitive tidak
        /// disembunyikan, karena hitbox primitive = satu-satunya visual (BodyPart sudah menggelapkan warnanya).
        /// </summary>
        private void SetLimbVisible(BodyPartType type, bool visible)
        {
            if (model == null || !profile.HideBrokenLimbMesh)
            {
                return;
            }

            Renderer limbRenderer = limbRenderers[(int)type];
            if (limbRenderer != null)
            {
                limbRenderer.enabled = visible;
            }

            if (type == BodyPartType.Head && helmet != null)
            {
                helmet.SetActive(visible);
            }
            else if (type == BodyPartType.RightArm && weapon != null)
            {
                weapon.SetActive(visible);
            }
        }

        // ------------------------------------------------------------------
        // Util
        // ------------------------------------------------------------------

        private static GameObject Pick(GameObject[] options, uint seed)
        {
            if (options == null || options.Length == 0)
            {
                return null;
            }

            return options[(int)(seed % (uint)options.Length)];
        }

        /// <summary>FNV-1a 32-bit: stabil di semua platform (string.GetHashCode bisa berbeda antar runtime).</summary>
        private static uint StableHash(string text)
        {
            uint hash = 2166136261u;
            for (int i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 16777619u;
            }

            return hash;
        }

        private static Transform FindDeep(Transform root, string childName)
        {
            if (root.name == childName)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
