using System;
using UnityEngine;

namespace TurnBasedTactics.Strategy
{
    /// <summary>
    /// Tiga sumber daya utama: Materials (bangun fasilitas & senjata), Tech (riset), Food/Supplies (rekrut & rawat).
    /// [Serializable] + field publik supaya JsonUtility bisa menyimpan langsung (tanpa reflection tambahan).
    /// </summary>
    [Serializable]
    public class ResourceWallet
    {
        public int materials;
        public int tech;
        public int food;

        public ResourceWallet()
        {
        }

        public ResourceWallet(int materials, int tech, int food)
        {
            this.materials = materials;
            this.tech = tech;
            this.food = food;
        }

        public bool IsEmpty => materials == 0 && tech == 0 && food == 0;

        public void Add(ResourceWallet other, float multiplier = 1f)
        {
            if (other == null)
            {
                return;
            }

            materials += Mathf.RoundToInt(other.materials * multiplier);
            tech += Mathf.RoundToInt(other.tech * multiplier);
            food += Mathf.RoundToInt(other.food * multiplier);
        }

        public bool CanAfford(ResourceWallet cost) =>
            cost == null || (materials >= cost.materials && tech >= cost.tech && food >= cost.food);

        public bool TrySpend(ResourceWallet cost)
        {
            if (!CanAfford(cost))
            {
                return false;
            }

            if (cost != null)
            {
                materials -= cost.materials;
                tech -= cost.tech;
                food -= cost.food;
            }

            return true;
        }

        public ResourceWallet Clone() => new ResourceWallet(materials, tech, food);

        public override string ToString() => $"Material {materials}, Tech {tech}, Food {food}";
    }
}
