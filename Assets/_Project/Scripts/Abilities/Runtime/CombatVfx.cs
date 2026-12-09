using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TurnBasedTactics.Abilities
{
    /// <summary>
    /// Efek visual sederhana bersama untuk semua skill: bola ledakan/aura yang membesar lalu memudar,
    /// garis sinar (beam), dan proyektil lob (bom/barrage). Semua objek dibuat sekali (pool kecil) di Awake
    /// dan dipakai ulang → tidak ada Instantiate/Destroy saat skill dipakai.
    /// Pool habis = efek dilewati (gameplay tidak bergantung pada visual).
    /// </summary>
    public class CombatVfx : MonoBehaviour
    {
        public static CombatVfx Instance { get; private set; }

        [SerializeField, Range(2, 12)] private int sphereCount = 6;
        [SerializeField, Range(1, 8)] private int lineCount = 3;

        private readonly List<GameObject> spheres = new List<GameObject>();
        private readonly List<Material> sphereMaterials = new List<Material>();
        private readonly List<LineRenderer> lines = new List<LineRenderer>();
        private readonly bool[] sphereBusy = new bool[12];
        private readonly bool[] lineBusy = new bool[8];
        private Material lineMaterial;

        private void Awake()
        {
            Instance = this;
            Shader shader = Shader.Find("Sprites/Default");
            lineMaterial = new Material(shader) { name = "VfxLine (Runtime)" };

            for (int i = 0; i < sphereCount; i++)
            {
                GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = $"VfxSphere_{i}";
                sphere.transform.SetParent(transform, false);
                Destroy(sphere.GetComponent<Collider>()); // visual saja: tidak boleh menghalangi peluru/LoS
                MeshRenderer renderer = sphere.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                Material material = new Material(shader) { name = $"VfxSphere_{i} (Runtime)" };
                renderer.sharedMaterial = material;
                sphereMaterials.Add(material);
                sphere.SetActive(false);
                spheres.Add(sphere);
            }

            for (int i = 0; i < lineCount; i++)
            {
                GameObject go = new GameObject($"VfxLine_{i}");
                go.transform.SetParent(transform, false);
                LineRenderer line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = lineMaterial;
                line.positionCount = 2;
                line.widthMultiplier = 0.12f;
                line.useWorldSpace = true;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                lines.Add(line);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            for (int i = 0; i < sphereMaterials.Count; i++)
            {
                Destroy(sphereMaterials[i]);
            }

            Destroy(lineMaterial);
        }

        /// <summary>Bola membesar & memudar (fire-and-forget).</summary>
        public void Burst(Vector3 center, float radius, Color color, float duration = 0.45f)
        {
            StartCoroutine(BurstRoutine(center, radius, color, duration));
        }

        /// <summary>Versi yang bisa ditunggu (yield return).</summary>
        public IEnumerator BurstRoutine(Vector3 center, float radius, Color color, float duration = 0.45f)
        {
            int index = Acquire(sphereBusy, spheres.Count);
            if (index < 0)
            {
                yield break;
            }

            Transform sphere = spheres[index].transform;
            Material material = sphereMaterials[index];
            sphere.gameObject.SetActive(true);
            sphere.position = center;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                sphere.localScale = Vector3.one * (radius * 2f * Mathf.Sqrt(t)); // cepat membesar di awal
                Color c = color;
                c.a *= 1f - t;
                material.color = c;
                yield return null;
            }

            sphere.gameObject.SetActive(false);
            sphereBusy[index] = false;
        }

        /// <summary>Garis sinar dari a ke b yang memudar (Mind Control, Marked, Field Repair).</summary>
        public IEnumerator BeamRoutine(Vector3 from, Vector3 to, Color color, float duration = 0.35f)
        {
            int index = Acquire(lineBusy, lines.Count);
            if (index < 0)
            {
                yield break;
            }

            LineRenderer line = lines[index];
            line.enabled = true;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                Color c = color;
                c.a *= 1f - Mathf.Clamp01(elapsed / duration);
                line.startColor = c;
                line.endColor = c;
                yield return null;
            }

            line.enabled = false;
            lineBusy[index] = false;
        }

        /// <summary>
        /// Proyektil melengkung dari 'from' ke 'to'. Posisi = lerp(from,to,t) + up * 4h·t(1−t)
        /// (parabola dengan puncak setinggi 'height' di tengah lintasan).
        /// </summary>
        public IEnumerator LobRoutine(Vector3 from, Vector3 to, float height, float duration, Color color)
        {
            int index = Acquire(sphereBusy, spheres.Count);
            if (index < 0)
            {
                yield break;
            }

            Transform sphere = spheres[index].transform;
            sphereMaterials[index].color = color;
            sphere.localScale = Vector3.one * 0.35f;
            sphere.gameObject.SetActive(true);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                sphere.position = Vector3.Lerp(from, to, t) + Vector3.up * (height * 4f * t * (1f - t));
                yield return null;
            }

            sphere.gameObject.SetActive(false);
            sphereBusy[index] = false;
        }

        private static int Acquire(bool[] busy, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (!busy[i])
                {
                    busy[i] = true;
                    return i;
                }
            }

            return -1;
        }
    }
}
