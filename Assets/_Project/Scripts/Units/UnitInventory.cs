using System;
using UnityEngine;
using System.Collections.Generic;
using TurnBasedTactics.Data;

namespace TurnBasedTactics.Units
{
    /// <summary>
    /// Inventori item satu unit (class C# biasa, dimiliki Unit; bukan MonoBehaviour supaya tidak perlu
    /// komponen tambahan di Prefab). Isi awal dari UnitDefinition.StartingItems; jumlah (charges) berkurang
    /// tiap item dipakai dan tidak kembali sampai pertempuran berikutnya.
    /// Slot dibuat sekali di awal (List dengan kapasitas tetap) → nol alokasi saat item dipakai.
    /// </summary>
    public class UnitInventory
    {
        /// <summary>Parameter: unit pemilik inventori yang berubah.</summary>
        public static event Action<Unit> OnAnyInventoryChanged;

        private readonly Unit owner;
        private readonly List<ItemDefinition> items;
        private readonly List<int> charges;

        public UnitInventory(Unit owner, ItemLoadout[] loadout)
        {
            this.owner = owner;
            int count = loadout != null ? loadout.Length : 0;
            items = new List<ItemDefinition>(count);
            charges = new List<int>(count);

            for (int i = 0; i < count; i++)
            {
                if (loadout[i].item == null || loadout[i].count <= 0)
                {
                    continue;
                }

                // Item yang sama dua kali di loadout digabung ke satu slot.
                int existing = items.IndexOf(loadout[i].item);
                if (existing >= 0)
                {
                    charges[existing] += loadout[i].count;
                }
                else
                {
                    items.Add(loadout[i].item);
                    charges.Add(loadout[i].count);
                }
            }
        }

        public Unit Owner => owner;
        public int SlotCount => items.Count;

        public ItemDefinition GetItem(int slot) => items[slot];
        public int GetCharges(int slot) => charges[slot];

        public int GetCharges(ItemDefinition item)
        {
            int slot = items.IndexOf(item);
            return slot >= 0 ? charges[slot] : 0;
        }

        /// <summary>Slot pertama berisi item bertipe T yang masih punya charge (dipakai AI).</summary>
        public bool TryFind<T>(out T item) where T : ItemDefinition
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (charges[i] > 0 && items[i] is T typed)
                {
                    item = typed;
                    return true;
                }
            }

            item = null;
            return false;
        }

        /// <summary>Tambah charge item (Extra Pockets). Item baru membuat slot baru (hanya di awal pertempuran).</summary>
        public void AddCharges(ItemDefinition item, int count)
        {
            if (item == null || count <= 0)
            {
                return;
            }

            int slot = items.IndexOf(item);
            if (slot >= 0)
            {
                charges[slot] += count;
            }
            else
            {
                items.Add(item);
                charges.Add(count);
            }

            OnAnyInventoryChanged?.Invoke(owner);
        }

        /// <summary>Set jumlah charge absolut (restore auto-save). Item yang belum ada dibuatkan slot.</summary>
        public void SetCharges(ItemDefinition item, int count)
        {
            if (item == null)
            {
                return;
            }

            int slot = items.IndexOf(item);
            if (slot < 0)
            {
                items.Add(item);
                charges.Add(Mathf.Max(0, count));
            }
            else
            {
                charges[slot] = Mathf.Max(0, count);
            }

            OnAnyInventoryChanged?.Invoke(owner);
        }

        /// <summary>Cari item di slot berdasarkan nama asset (restore auto-save).</summary>
        public ItemDefinition FindByName(string assetName)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].name == assetName)
                {
                    return items[i];
                }
            }

            return null;
        }

        public bool TryConsume(ItemDefinition item)
        {
            int slot = items.IndexOf(item);
            if (slot < 0 || charges[slot] <= 0)
            {
                return false;
            }

            charges[slot]--;
            OnAnyInventoryChanged?.Invoke(owner);
            return true;
        }
    }
}
