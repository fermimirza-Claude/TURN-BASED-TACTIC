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

            BuildModel();
            BuildSockets();
            AttachAccessories();
            RefreshMutations();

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
            helmet = Attach(Pick(profile.Helmets, seed), VisualSocket.Head, Vector3.zero, Vector3.zero);
            Attach(Pick(profile.Backpacks, seed / 7u), VisualSocket.Back, Vector3.zero, Vector3.zero);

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
