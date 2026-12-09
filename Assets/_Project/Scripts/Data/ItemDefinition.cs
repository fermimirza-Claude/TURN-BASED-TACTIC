using System;
using UnityEngine;

namespace TurnBasedTactics.Data
{
    /// <summary>Cara item memilih sasaran.</summary>
    public enum ItemTargeting
    {
        /// <summary>Tile tanah mana saja dalam jangkauan (granat).</summary>
        GroundTile,

        /// <summary>Unit kawan (termasuk diri sendiri) dalam jangkauan (medkit).</summary>
        FriendlyUnit
    }

    /// <summary>
    /// Data dasar semua item (ScriptableObject abstrak). Turunan menambah angka khususnya
    /// (GrenadeDefinition, MedkitDefinition). Eksekusi efek ada di ItemActionSystem (runtime), supaya asset
    /// data tetap murni angka dan bisa dipakai ulang oleh pemain maupun AI.
    /// </summary>
    public abstract class ItemDefinition : ScriptableObject
    {
        [Header("Identitas")]
        [SerializeField] private string displayName = "Item";

        [Tooltip("Label pendek di tombol HUD (huruf besar, ≤ 8 huruf supaya muat di HP).")]
        [SerializeField] private string buttonLabel = "ITEM";

        [Header("Pemakaian")]
        [SerializeField, Min(0)] private int actionPointCost = 2;

        [Tooltip("Jangkauan maksimum dalam tile dari pemakai.")]
        [SerializeField, Min(0f)] private float maxRangeTiles = 1f;

        [Tooltip("Butuh minimal satu tangan utuh (melempar / memasang perban).")]
        [SerializeField] private bool requiresFreeArm = true;

        public string DisplayName => displayName;
        public string ButtonLabel => buttonLabel;
        public int ActionPointCost => actionPointCost;
        public float MaxRangeTiles => maxRangeTiles;
        public bool RequiresFreeArm => requiresFreeArm;

        public abstract ItemTargeting Targeting { get; }

        /// <summary>Ringkasan angka untuk teks HUD, mis. "50 dmg, radius 3 m".</summary>
        public abstract string Summary { get; }
    }

    /// <summary>Isi awal inventori di UnitDefinition: item + jumlah.</summary>
    [Serializable]
    public struct ItemLoadout
    {
        public ItemDefinition item;
        [Min(0)] public int count;

        public ItemLoadout(ItemDefinition item, int count)
        {
            this.item = item;
            this.count = count;
        }
    }
}
