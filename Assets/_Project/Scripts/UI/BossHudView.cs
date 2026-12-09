using System.Text;
using TurnBasedTactics.Boss;
using TurnBasedTactics.Combat;
using TurnBasedTactics.Units;
using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Bar HP boss + daftar organ (Tahap 16) di atas-tengah HUD pertempuran. Muncul saat BossAnatomy.OnBossSpawned,
    /// diperbarui HANYA saat event (damage, organ berubah/hancur, heal), hilang saat boss tumbang.
    /// Daftar organ = satu Text rich-text (1 draw call, lebih murah dari 6 bar terpisah di Android); string dibangun
    /// ulang dengan StringBuilder yang dipakai ulang, hanya saat event.
    /// Panel ini ikut menampilkan tooltip tekan-lama (LongPressTooltip) berisi efek tiap organ.
    /// </summary>
    public class BossHudView : MonoBehaviour
    {
        private static readonly Color PanelColor = new Color(0.12f, 0.04f, 0.08f, 0.88f);
        private static readonly Color BarBack = new Color(0.25f, 0.1f, 0.12f, 1f);
        private static readonly Color BarFill = new Color(0.85f, 0.2f, 0.35f, 1f);

        private GameObject panel;
        private Text title;
        private RectTransform fill;
        private Text organs;
        private BossAnatomy boss;
        private readonly StringBuilder builder = new StringBuilder(256);

        private void Start()
        {
            Transform parent = RuntimeUi.SafeAreaOf(transform);
            Image background = RuntimeUi.NewPanel("BossPanel", parent, new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(860f, 128f), PanelColor, true);
            panel = background.gameObject;

            title = RuntimeUi.NewText("Title", panel.transform, 28, TextAnchor.UpperLeft, Color.white);
            title.rectTransform.offsetMax = new Vector2(-12f, -6f);

            Image back = RuntimeUi.NewPanel("HpBack", panel.transform, new Vector2(0f, 1f), new Vector2(16f, -46f), new Vector2(828f, 18f), BarBack, false);
            Image fillImage = RuntimeUi.NewPanel("HpFill", back.transform, new Vector2(0f, 0f), Vector2.zero, Vector2.zero, BarFill, false);
            fill = fillImage.rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;

            organs = RuntimeUi.NewText("Organs", panel.transform, 22, TextAnchor.LowerLeft, new Color(0.95f, 0.85f, 0.85f));

            LongPressTooltip tooltip = panel.AddComponent<LongPressTooltip>();
            tooltip.SetProvider(BuildTooltip);

            panel.SetActive(false);
            BossAnatomy.OnBossSpawned += HandleSpawned;
            BossAnatomy.OnAnyLimbChanged += HandleLimb;
            BossAnatomy.OnAnyLimbDestroyed += HandleLimb;
            Unit.OnAnyUnitDamaged += HandleDamaged;
            Unit.OnAnyUnitHealed += HandleHealed;
            Unit.OnAnyUnitDied += HandleDied;
            if (BossAnatomy.Current != null)
            {
                HandleSpawned(BossAnatomy.Current);
            }
        }

        private void OnDestroy()
        {
            BossAnatomy.OnBossSpawned -= HandleSpawned;
            BossAnatomy.OnAnyLimbChanged -= HandleLimb;
            BossAnatomy.OnAnyLimbDestroyed -= HandleLimb;
            Unit.OnAnyUnitDamaged -= HandleDamaged;
            Unit.OnAnyUnitHealed -= HandleHealed;
            Unit.OnAnyUnitDied -= HandleDied;
        }

        private void HandleSpawned(BossAnatomy anatomy)
        {
            boss = anatomy;
            panel.SetActive(true);
            Refresh();
        }

        private void HandleLimb(BossAnatomy anatomy, int index)
        {
            if (anatomy == boss)
            {
                Refresh();
            }
        }

        private void HandleDamaged(Unit unit, DamageInfo info)
        {
            if (boss != null && unit == boss.Unit)
            {
                Refresh();
            }
        }

        private void HandleHealed(Unit unit, int amount) => HandleDamaged(unit, default);

        private void HandleDied(Unit unit)
        {
            if (boss != null && unit == boss.Unit)
            {
                panel.SetActive(false);
                boss = null;
            }
        }

        private void Refresh()
        {
            if (boss == null || boss.Unit == null)
            {
                return;
            }

            Unit unit = boss.Unit;
            title.text = $"<b>{boss.Definition.BossTitle.ToUpperInvariant()}</b>   HP {unit.HitPoints}/{unit.MaxHitPoints}   <size=20>(tahan untuk info organ)</size>";
            fill.anchorMax = new Vector2(Mathf.Clamp01(unit.HitPoints / (float)Mathf.Max(1, unit.MaxHitPoints)), 1f);

            builder.Clear();
            for (int i = 0; i < boss.LimbCount; i++)
            {
                if (i > 0)
                {
                    builder.Append("   ");
                }

                if (boss.IsLimbDestroyed(i))
                {
                    builder.Append("<color=#777777>").Append(boss.GetLimbName(i)).Append(" X</color>");
                }
                else
                {
                    builder.Append(boss.GetLimbName(i)).Append(' ').Append(boss.GetLimbHitPoints(i));
                }
            }

            organs.text = builder.ToString();
        }

        private string BuildTooltip()
        {
            if (boss == null)
            {
                return string.Empty;
            }

            StringBuilder text = new StringBuilder(512);
            text.Append("<b>").Append(boss.Definition.BossTitle).Append("</b> — boss 2x2, tidak bisa bergerak.\n");
            for (int i = 0; i < boss.LimbCount; i++)
            {
                text.Append("• <b>").Append(boss.GetLimbName(i)).Append("</b> (")
                    .Append(boss.GetLimbHitPoints(i)).Append('/').Append(boss.GetLimbMaxHitPoints(i)).Append("): ")
                    .Append(DescribeRole(boss.GetLimbRole(i))).Append('\n');
            }

            return text.ToString();
        }

        private static string DescribeRole(BossLimbRole role)
        {
            switch (role)
            {
                case BossLimbRole.Core: return "karapas inti. Hancurkan agar organ lain lebih tembus ke HP inti.";
                case BossLimbRole.Crown: return "mahkota psionik, titik lemah. Hancur = tembakan boss meleset.";
                case BossLimbRole.AcidCannon: return "meriam asam. Hancur = boss tidak bisa menembak.";
                case BossLimbRole.Claw: return "cakar. Menyapu prajurit yang menempel tiap giliran musuh.";
                case BossLimbRole.SpawnSac: return "kantung telur. Menetaskan Crabman tiap 2 giliran.";
                default: return string.Empty;
            }
        }
    }
}
