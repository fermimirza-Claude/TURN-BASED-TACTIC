using System.Collections.Generic;
using System.IO;
using System.Text;
using TurnBasedTactics.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TurnBasedTactics.EditorTools
{
    /// <summary>
    /// Tahap 19 — audit UI sentuh untuk Android. Jalankan saat Play (banyak HUD dibangun runtime):
    /// Tools > Turn Based Tactics > Audit UI Sentuh (Play Mode). Hasil di Logs/UiAudit.txt + ringkasan di Console.
    ///
    /// Yang dicek (semua dalam unit referensi CanvasScaler 1920x1080, lalu dikonversi ke mm di HP acuan 6,5"):
    ///  1. Tombol aktif yang area sentuh efektifnya (visual ∪ HitArea) &lt; TouchTargets.MinTouchSize.
    ///  2. Teks aktif dengan fontSize &lt; MinFontSize (terlalu kecil dibaca di HP).
    ///  3. Pasangan tombol yang area sentuhnya saling tumpang-tindih (salah ketuk).
    /// </summary>
    public static class Stage19UiAudit
    {
        private const string ReportPath = "Logs/UiAudit.txt";
        private const int MinFontSize = 22;

        // HP acuan: 6,5" 2400x1080 → sisi pendek ±68 mm untuk 1080 px; CanvasScaler 1920x1080 match 0,5 → scale ≈ 1,118.
        private const float ReferenceShortSideMm = 68f;
        private const float ReferenceScale = 1.118f;

        [MenuItem("Tools/Turn Based Tactics/Audit UI Sentuh (Play Mode)")]
        public static void Run()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[UiAudit] Jalankan saat Play Mode: HUD battle/geoscape dibangun saat runtime.");
                return;
            }

            Canvas.ForceUpdateCanvases();
            var report = new StringBuilder(4096);
            report.AppendLine("Audit UI sentuh — " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            report.AppendLine($"Minimum area sentuh {TouchTargets.MinTouchSize} unit (≈{UnitsToMm(TouchTargets.MinTouchSize):0.0} mm di HP 6,5\"), font minimum {MinFontSize}.");

            int smallTargets = 0, smallTexts = 0, overlaps = 0, totalButtons = 0, padded = 0;
            for (int s = 0; s < SceneManager.sceneCount; s++)
            {
                Scene scene = SceneManager.GetSceneAt(s);
                if (!scene.isLoaded)
                {
                    continue;
                }

                report.AppendLine().AppendLine("== Scene " + scene.name);
                var targets = new List<(Selectable sel, Canvas canvas, Rect rect)>();
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Selectable sel in root.GetComponentsInChildren<Selectable>(false))
                    {
                        Canvas canvas = sel.GetComponentInParent<Canvas>();
                        if (canvas == null || !sel.IsInteractable())
                        {
                            continue;
                        }

                        canvas = canvas.rootCanvas;
                        totalButtons++;
                        Rect rect = EffectiveRect((RectTransform)sel.transform, canvas, out bool hasHitArea);
                        if (hasHitArea)
                        {
                            padded++;
                        }

                        targets.Add((sel, canvas, rect));
                        if (rect.width + 0.5f < TouchTargets.MinTouchSize || rect.height + 0.5f < TouchTargets.MinTouchSize)
                        {
                            smallTargets++;
                            report.AppendLine($"  [KECIL] {PathOf(sel.transform)}  {rect.width:0}x{rect.height:0} unit (≈{UnitsToMm(rect.width):0.0}x{UnitsToMm(rect.height):0.0} mm)");
                        }
                    }

                    foreach (Text text in root.GetComponentsInChildren<Text>(false))
                    {
                        if (text.enabled && text.fontSize < MinFontSize && !string.IsNullOrEmpty(text.text)
                            && text.GetComponentInParent<Canvas>() != null && text.transform.root.name != "PerfOverlay")
                        {
                            smallTexts++;
                            report.AppendLine($"  [FONT] {PathOf(text.transform)}  size {text.fontSize} (≈{UnitsToMm(text.fontSize):0.0} mm)");
                        }
                    }
                }

                // Tumpang-tindih: O(n²), n = puluhan tombol → murah, dan ini hanya alat Editor.
                for (int a = 0; a < targets.Count; a++)
                {
                    for (int b = a + 1; b < targets.Count; b++)
                    {
                        if (targets[a].canvas != targets[b].canvas || targets[a].sel.transform.IsChildOf(targets[b].sel.transform)
                            || targets[b].sel.transform.IsChildOf(targets[a].sel.transform))
                        {
                            continue;
                        }

                        Rect ra = targets[a].rect, rb = targets[b].rect;
                        float ox = Mathf.Min(ra.xMax, rb.xMax) - Mathf.Max(ra.xMin, rb.xMin);
                        float oy = Mathf.Min(ra.yMax, rb.yMax) - Mathf.Max(ra.yMin, rb.yMin);
                        if (ox > 4f && oy > 4f)
                        {
                            overlaps++;
                            report.AppendLine($"  [TUMPANG] {PathOf(targets[a].sel.transform)} ↔ {PathOf(targets[b].sel.transform)}  ({ox:0}x{oy:0} unit)");
                        }
                    }
                }
            }

            string summary = $"[UiAudit] SELESAI: {totalButtons} tombol aktif ({padded} diberi HitArea), {smallTargets} terlalu kecil, {overlaps} tumpang-tindih, {smallTexts} teks < {MinFontSize}.";
            report.AppendLine().AppendLine(summary);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, report.ToString());
            Debug.Log(summary + " Detail: " + ReportPath);
        }

        /// <summary>
        /// Rect sentuh efektif dalam unit canvas root: gabungan rect tombol dan child HitArea (bila aktif).
        /// Sudut dunia dikonversi ke ruang lokal canvas root lalu dibagi scale canvas tidak perlu karena
        /// InverseTransformPoint ke RectTransform canvas sudah menghasilkan unit referensi.
        /// </summary>
        private static Rect EffectiveRect(RectTransform rect, Canvas canvas, out bool hasHitArea)
        {
            Rect result = CanvasRect(rect, canvas);
            Transform hit = rect.Find(TouchTargets.HitAreaName);
            hasHitArea = hit != null && hit.gameObject.activeSelf;
            if (hasHitArea)
            {
                Rect hitRect = CanvasRect((RectTransform)hit, canvas);
                result = Rect.MinMaxRect(Mathf.Min(result.xMin, hitRect.xMin), Mathf.Min(result.yMin, hitRect.yMin),
                    Mathf.Max(result.xMax, hitRect.xMax), Mathf.Max(result.yMax, hitRect.yMax));
            }

            return result;
        }

        private static readonly Vector3[] Corners = new Vector3[4];

        private static Rect CanvasRect(RectTransform rect, Canvas canvas)
        {
            rect.GetWorldCorners(Corners);
            Transform canvasTransform = canvas.transform;
            Vector3 min = canvasTransform.InverseTransformPoint(Corners[0]);
            Vector3 max = canvasTransform.InverseTransformPoint(Corners[2]);
            return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
        }

        /// <summary>Unit referensi → mm di HP acuan: unit × scale = px fisik; px × (68 mm / 1080 px).</summary>
        private static float UnitsToMm(float units)
        {
            return units * ReferenceScale * (ReferenceShortSideMm / 1080f);
        }

        private static string PathOf(Transform t)
        {
            string path = t.name;
            while (t.parent != null && !(t.parent.GetComponent<Canvas>() != null && t.parent.parent == null))
            {
                t = t.parent;
                path = t.name + "/" + path;
            }

            return path;
        }
    }
}
