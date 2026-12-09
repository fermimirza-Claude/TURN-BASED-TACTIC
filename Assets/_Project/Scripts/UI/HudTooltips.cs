using System.Text;
using TurnBasedTactics.Abilities;
using TurnBasedTactics.Actions;
using TurnBasedTactics.Data;
using TurnBasedTactics.Units;
using UnityEngine;
using UnityEngine.UI;

namespace TurnBasedTactics.UI
{
    /// <summary>
    /// Memasang tooltip tekan-lama (Tahap 16) ke elemen BattleHud yang sudah ada, tanpa mengubah BattleHud:
    ///  - tombol item (granat/medkit): ringkasan efek + biaya AP,
    ///  - tombol Overwatch: aturan siaga,
    ///  - panel unit: daftar status effect & luka limb unit terpilih beserta sisa giliran.
    /// (Tombol skill & pasif dipasang AbilityBarView sendiri, organ boss oleh BossHudView.)
    /// </summary>
    [RequireComponent(typeof(BattleHud))]
    public class HudTooltips : MonoBehaviour
    {
        private void Start()
        {
            BattleHud hud = GetComponent<BattleHud>();
            Button[] items = hud.ItemButtons;
            for (int i = 0; items != null && i < items.Length; i++)
            {
                int slot = i;
                Attach(items[i] != null ? items[i].gameObject : null, () => DescribeItem(slot));
            }

            Attach(hud.OverwatchButton != null ? hud.OverwatchButton.gameObject : null, DescribeOverwatch);

            // Panel unit: Image latar harus raycastTarget agar bisa ditekan-lama.
            GameObject panel = hud.UnitPanel;
            if (panel != null)
            {
                Image image = panel.GetComponent<Image>();
                if (image != null)
                {
                    image.raycastTarget = true;
                }

                Attach(panel, DescribeUnitStatus);
            }
        }

        private static void Attach(GameObject target, System.Func<string> provider)
        {
            if (target == null)
            {
                return;
            }

            LongPressTooltip tooltip = target.GetComponent<LongPressTooltip>();
            if (tooltip == null)
            {
                tooltip = target.AddComponent<LongPressTooltip>();
            }

            tooltip.SetProvider(provider);
        }

        private static Unit Selected => UnitActionSystem.Instance != null ? UnitActionSystem.Instance.SelectedUnit : null;

        private static string DescribeItem(int slot)
        {
            Unit unit = Selected;
            if (unit == null || unit.Inventory == null || slot >= unit.Inventory.SlotCount)
            {
                return string.Empty;
            }

            ItemDefinition item = unit.Inventory.GetItem(slot);
            if (item == null)
            {
                return string.Empty;
            }

            StringBuilder text = new StringBuilder(160);
            text.Append("<b>").Append(item.DisplayName).Append("</b>   ").Append(unit.GetItemCost(item)).Append(" AP · sisa ")
                .Append(unit.Inventory.GetCharges(slot)).Append('\n').Append(item.Summary);
            if (item.MaxRangeTiles > 1.01f)
            {
                text.Append("\nJangkauan lempar ").Append(item.MaxRangeTiles.ToString("0.#")).Append(" tile");
            }

            if (item.RequiresFreeArm)
            {
                text.Append("\nButuh minimal satu tangan utuh.");
            }

            return text.ToString();
        }

        private static string DescribeOverwatch()
        {
            Unit unit = Selected;
            string cost = unit != null ? unit.ShotCost.ToString() : "?";
            return "<b>OVERWATCH (siaga)</b>\nMemakai SEMUA sisa AP (minimal " + cost +
                   " AP). Unit otomatis menembak musuh pertama yang bergerak di dalam pandangannya saat giliran musuh.";
        }

        private static string DescribeUnitStatus()
        {
            Unit unit = Selected;
            if (unit == null)
            {
                return string.Empty;
            }

            StringBuilder text = new StringBuilder(256);
            text.Append("<b>").Append(unit.name).Append("</b>  ").Append(unit.ClassName).Append("  HP ")
                .Append(unit.HitPoints).Append('/').Append(unit.MaxHitPoints);

            UnitLimbs limbs = unit.Limbs;
            if (limbs != null && limbs.StatusText.Length > 0)
            {
                text.Append("\n<color=#ff8080>Luka: ").Append(limbs.StatusText).Append("</color>");
            }

            UnitAbilities abilities = unit.Abilities;
            if (abilities != null)
            {
                var statuses = abilities.Statuses;
                for (int i = 0; i < statuses.Count; i++)
                {
                    StatusEffectDefinition status = statuses[i].Definition;
                    if (status == null)
                    {
                        continue;
                    }

                    text.Append("\n• <b>").Append(status.DisplayName).Append("</b> (").Append(statuses[i].Remaining).Append(" giliran)");
                    if (!string.IsNullOrEmpty(status.Description))
                    {
                        text.Append(": ").Append(status.Description);
                    }
                }
            }

            if (text.Length < 60 && (abilities == null || abilities.Statuses.Count == 0))
            {
                text.Append("\nTidak ada status aktif. Tekan-lama tombol skill/item untuk penjelasan.");
            }

            return text.ToString();
        }
    }
}
