using System.Collections.Generic;
using UnityEngine;

namespace TurnBasedTactics.Visuals
{
    /// <summary>
    /// Pool ParticleSystem per prefab (efek limb hancur, nanti juga muzzle flash / impact).
    /// Dibuat otomatis saat pertama dipakai. Instance dikembalikan ke pool setelah 'lifetime' detik
    /// lewat daftar aktif yang dicek di Update (tanpa coroutine → tanpa alokasi per efek).
    /// </summary>
    public class VfxPool : MonoBehaviour
    {
        private struct ActiveEffect
        {
            public GameObject prefab;
            public ParticleSystem system;
            public float releaseTime;
        }

        private static VfxPool instance;

        [Tooltip("Durasi sebelum efek dikembalikan ke pool.")]
        [SerializeField, Min(0.2f)] private float lifetime = 2f;

        private readonly Dictionary<GameObject, Stack<ParticleSystem>> pools = new Dictionary<GameObject, Stack<ParticleSystem>>(4);
        private readonly List<ActiveEffect> active = new List<ActiveEffect>(16);

        public static VfxPool Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new GameObject("VfxPool").AddComponent<VfxPool>();
                }

                return instance;
            }
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        /// <summary>Siapkan beberapa instance di awal misi supaya Instantiate tidak terjadi di tengah pertempuran.</summary>
        public void Prewarm(GameObject prefab, int count)
        {
            if (prefab == null)
            {
                return;
            }

            Stack<ParticleSystem> pool = GetPool(prefab);
            for (int i = pool.Count; i < count; i++)
            {
                ParticleSystem system = Create(prefab);
                if (system != null)
                {
                    pool.Push(system);
                }
            }
        }

        /// <summary>Mainkan efek di posisi dunia dengan warna awal partikel tertentu.</summary>
        public void Play(GameObject prefab, Vector3 position, Color color)
        {
            if (prefab == null)
            {
                return;
            }

            Stack<ParticleSystem> pool = GetPool(prefab);
            ParticleSystem system = pool.Count > 0 ? pool.Pop() : Create(prefab);
            if (system == null)
            {
                return;
            }

            system.transform.position = position;
            ParticleSystem.MainModule main = system.main;
            main.startColor = color;
            system.gameObject.SetActive(true);
            system.Play(true);
            active.Add(new ActiveEffect { prefab = prefab, system = system, releaseTime = Time.time + lifetime });
        }

        private void Update()
        {
            // Iterasi mundur supaya RemoveAt aman; swap-remove tidak dipakai agar urutan rilis tetap FIFO.
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (Time.time < active[i].releaseTime)
                {
                    continue;
                }

                ActiveEffect effect = active[i];
                active.RemoveAt(i);
                if (effect.system == null)
                {
                    continue;
                }

                effect.system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                effect.system.gameObject.SetActive(false);
                GetPool(effect.prefab).Push(effect.system);
            }
        }

        private Stack<ParticleSystem> GetPool(GameObject prefab)
        {
            if (!pools.TryGetValue(prefab, out Stack<ParticleSystem> pool))
            {
                pool = new Stack<ParticleSystem>(4);
                pools[prefab] = pool;
            }

            return pool;
        }

        private ParticleSystem Create(GameObject prefab)
        {
            GameObject go = Instantiate(prefab, transform);
            go.SetActive(false);
            ParticleSystem system = go.GetComponent<ParticleSystem>(); // sekali per instance, bukan per frame
            if (system == null)
            {
                Debug.LogWarning($"[VfxPool] Prefab '{prefab.name}' tidak punya ParticleSystem di root.");
                Destroy(go);
            }

            return system;
        }
    }
}
