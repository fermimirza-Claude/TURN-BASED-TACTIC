using System.Collections.Generic;
using System;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Data;
using UnityEngine;

namespace TurnBasedTactics.Visuals
{
    /// <summary>Model senjata untuk satu WeaponDefinition (ditempel di Socket_Weapon).</summary>
    [Serializable]
    public struct WeaponVisual
    {
        public WeaponDefinition weapon;
        public GameObject prefab;
    }

    /// <summary>
    /// Tahap 17d: helm + ransel khas satu kelas, supaya 10 kelas terbaca dari siluet (bukan cuma warna palet).
    /// Slot kosong (null) = pakai pilihan acak dari daftar umum helmets/backpacks.
    /// </summary>
    [Serializable]
    public struct ClassVisualKit
    {
        public UnitClassDefinition unitClass;
        public GameObject helmet;
        public GameObject backpack;
    }

    /// <summary>Bagian tubuh tambahan dari mutasi alien (Tahap 12) yang muncul bila unit memiliki pasif mutasi itu.</summary>
    [Serializable]
    public struct MutationVisual
    {
        public MutationPassive mutation;
        public VisualSocket socket;
        public GameObject prefab;
        public Vector3 localPosition;
        public Vector3 localEulerAngles;
    }

    /// <summary>
    /// Data tampilan satu jenis tubuh (humanoid prajurit, Crabman, ...). Logika ada di UnitVisualController;
    /// SO ini hanya referensi aset sehingga artis bisa menukar model tanpa menyentuh kode.
    ///
    /// Dua mode:
    ///  1. modelPrefab diisi (FBX dari Blender): model di-Instantiate di bawah unit, mesh anggota tubuh dicari
    ///     lewat nama ("Limb_Head", ...), socket lewat "Socket_*" / tulang Mixamo. Renderer hitbox primitive
    ///     dimatikan (collider tetap dipakai untuk balistik).
    ///  2. modelPrefab kosong (prototipe sekarang): primitive tetap tampil, socket dibuat dari offset di bawah.
    /// </summary>
    [CreateAssetMenu(menuName = "Turn Based Tactics/Visuals/Unit Visual Profile", fileName = "VP_Humanoid")]
    public class UnitVisualProfile : ScriptableObject
    {
        [Header("Model")]
        [Tooltip("FBX/Prefab model (kaki di origin, hadap +Z, tinggi ±2 m). Kosong = pakai primitive prototipe.")]
        [SerializeField] private GameObject modelPrefab;
        [Tooltip("Nama mesh per bagian tubuh, urut BodyPartType: Head, Torso, LeftArm, RightArm, Legs.")]
        [SerializeField] private string[] limbMeshNames = { "Limb_Head", "Limb_Torso", "Limb_ArmL", "Limb_ArmR", "Limb_Legs" };
        [Tooltip("Sembunyikan mesh bagian tubuh yang hancur (mode model). Mode primitive hanya menggelapkan warna.")]
        [SerializeField] private bool hideBrokenLimbMesh = true;

        [Header("Palet")]
        [SerializeField] private ClassPalette palette;

        [Header("Aksesori (dipilih deterministik dari nama unit)")]
        [Tooltip("Maks 4 helm. Slot kosong (null) = tanpa helm.")]
        [SerializeField] private GameObject[] helmets = new GameObject[0];
        [Tooltip("Maks 3 ransel.")]
        [SerializeField] private GameObject[] backpacks = new GameObject[0];
        [SerializeField] private WeaponVisual[] weapons = new WeaponVisual[0];
        [Tooltip("Model senjata bila WeaponDefinition unit tidak ada di daftar.")]
        [SerializeField] private GameObject defaultWeapon;
        [SerializeField] private MutationVisual[] mutations = new MutationVisual[0];
        [Tooltip("Tahap 17d: helm/ransel khas per kelas (didahulukan dari pilihan acak di atas).")]
        [SerializeField] private ClassVisualKit[] classKits = new ClassVisualKit[0];

        [Header("Efek")]
        [Tooltip("Prefab ParticleSystem saat bagian tubuh hancur (di-pool).")]
        [SerializeField] private GameObject limbBreakVfx;

        [Header("Socket mode primitive (ruang lokal unit, pivot di tengah badan)")]
        [SerializeField] private Vector3[] placeholderSocketPositions =
        {
            new Vector3(0f, 0.95f, 0f),    // Head: di atas bola kepala
            new Vector3(0f, 0.25f, -0.3f), // Back
            new Vector3(0.44f, -0.1f, 0.3f), // Weapon: depan tangan kanan
            new Vector3(0f, -0.55f, 0f)    // Legs
        };

        [Header("Skala (Tahap 20)")]
        [Tooltip("Skala visual + hitbox unit, berporos di kaki. 1,13 = 13% lebih besar agar unit terbaca di layar HP. " +
                 "Sampel tubuh Line of Sight tidak ikut berubah (tinggi tetap), jadi aturan cover tidak bergeser.")]
        [SerializeField, Range(0.8f, 1.4f)] private float visualScale = 1.13f;

        public float VisualScale => visualScale;
        public GameObject ModelPrefab => modelPrefab;
        public GameObject DefaultWeapon => defaultWeapon;
        public bool HideBrokenLimbMesh => hideBrokenLimbMesh;
        public ClassPalette Palette => palette;
        public GameObject[] Helmets => helmets;
        public GameObject[] Backpacks => backpacks;
        public MutationVisual[] Mutations => mutations;
        public GameObject LimbBreakVfx => limbBreakVfx;

        /// <summary>Kit kelas (helm/ransel khas). false bila kelas tidak terdaftar.</summary>
        public bool TryGetClassKit(UnitClassDefinition unitClass, out ClassVisualKit kit)
        {
            if (unitClass != null && classKits != null)
            {
                for (int i = 0; i < classKits.Length; i++)
                {
                    if (classKits[i].unitClass == unitClass)
                    {
                        kit = classKits[i];
                        return true;
                    }
                }
            }

            kit = default;
            return false;
        }

        /// <summary>Dipakai Editor setup (Tahap 17d) untuk mengisi aset produksi Blender.</summary>
        public void ConfigureProduction(ClassVisualKit[] kits, WeaponVisual[] weaponVisuals, GameObject[] helmetOptions,
            GameObject[] backpackOptions, MutationVisual[] mutationVisuals)
        {
            if (kits != null) classKits = kits;
            if (weaponVisuals != null) weapons = weaponVisuals;
            if (helmetOptions != null) helmets = helmetOptions;
            if (backpackOptions != null) backpacks = backpackOptions;
            if (mutationVisuals != null) mutations = mutationVisuals;
        }

        public string GetLimbMeshName(BodyPartType type)
        {
            int index = (int)type;
            return limbMeshNames != null && index < limbMeshNames.Length ? limbMeshNames[index] : null;
        }

        public Vector3 GetPlaceholderSocketPosition(VisualSocket socket)
        {
            int index = (int)socket;
            return placeholderSocketPositions != null && index < placeholderSocketPositions.Length
                ? placeholderSocketPositions[index]
                : Vector3.zero;
        }

        /// <summary>Semua prefab senjata unik (default + per WeaponDefinition) — untuk uji socket.</summary>
        public void CollectWeaponPrefabs(List<GameObject> output)
        {
            output.Clear();
            if (defaultWeapon != null)
            {
                output.Add(defaultWeapon);
            }

            for (int i = 0; i < weapons.Length; i++)
            {
                if (weapons[i].prefab != null && !output.Contains(weapons[i].prefab))
                {
                    output.Add(weapons[i].prefab);
                }
            }
        }

        public GameObject GetWeaponPrefab(WeaponDefinition weapon)
        {
            for (int i = 0; i < weapons.Length; i++)
            {
                if (weapons[i].weapon == weapon && weapons[i].prefab != null)
                {
                    return weapons[i].prefab;
                }
            }

            return defaultWeapon;
        }

        public void Configure(GameObject model, ClassPalette classPalette, GameObject[] helmetOptions, GameObject[] backpackOptions,
            GameObject fallbackWeapon, MutationVisual[] mutationVisuals, GameObject breakVfx)
        {
            modelPrefab = model;
            palette = classPalette;
            helmets = helmetOptions;
            backpacks = backpackOptions;
            defaultWeapon = fallbackWeapon;
            mutations = mutationVisuals;
            limbBreakVfx = breakVfx;
        }
    }
}
