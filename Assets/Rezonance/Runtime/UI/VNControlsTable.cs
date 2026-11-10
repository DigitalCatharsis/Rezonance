// REZONANCE VN ENGINE - the one place that knows what every key does (UI module).
// The bottom strip, the controls screen and the pause menu badges all read this table, so a binding can
// never be documented in one place and implemented in another. Key text is either a literal ("Ctrl") or a
// ui.key.* localization key for the handful of names that differ by language ("Пробел" / "Space").
using System;
using System.Collections.Generic;
using UnityEngine;
using Rezonance.VN.Core;

namespace Rezonance.VN.UI
{
    /// <summary>One row of the controls reference.</summary>
    public sealed class VNControlRow
    {
        /// <summary>Literal key name or a ui.key.* localization key.</summary>
        public string key;
        /// <summary>ui.* key naming the action.</summary>
        public string labelKey;
        /// <summary>Optional ui.help.* note that qualifies the action.</summary>
        public string noteKey;
        /// <summary>Command this row stands for, when a badge can be drawn for it.</summary>
        public VNCommand command;

        public VNControlRow(string key, string labelKey, string noteKey, VNCommand command)
        {
            this.key = key;
            this.labelKey = labelKey;
            this.noteKey = noteKey;
            this.command = command;
        }
    }

    /// <summary>One headed block of rows: "Чтение", "Режимы", "Экраны", "Сохранения".</summary>
    public sealed class VNControlSection
    {
        public string titleKey;
        public VNControlRow[] rows;

        public VNControlSection(string titleKey, params VNControlRow[] rows)
        {
            this.titleKey = titleKey;
            this.rows = rows ?? Array.Empty<VNControlRow>();
        }
    }

    /// <summary>Immutable binding reference shared by every surface that explains the controls.</summary>
    public static class VNControlsTable
    {
        /// <summary>Key shown for the space bar - the only modifier name that reads differently per language.</summary>
        public const string KeySpace = "ui.key.space";

        /// <summary>Key shown for the left mouse button / a screen tap.</summary>
        public const string KeyPointer = "ui.key.mouse_left";

        /// <summary>Key shown for the arrow cluster.</summary>
        public const string KeyArrows = "ui.key.arrows";

        private static readonly VNControlSection[] SectionsValue =
        {
            new VNControlSection("ui.help.reading",
                new VNControlRow(KeySpace, "ui.game.advance", "ui.help.note_advance", VNCommand.Advance),
                new VNControlRow("Enter", "ui.game.advance", null, VNCommand.Advance),
                new VNControlRow(KeyPointer, "ui.game.advance", "ui.help.note_click", VNCommand.Advance),
                new VNControlRow(KeyArrows, "ui.game.choose", null, VNCommand.Navigate),
                new VNControlRow("1-9", "ui.game.choose", null, VNCommand.Choose),
                new VNControlRow("Backspace", "ui.game.skip_to_choice", "ui.help.note_hop", VNCommand.SkipToChoice)),

            new VNControlSection("ui.help.modes",
                // Shift on the keyboard is a hold, so the row documents the press command; the HUD chip that
                // latches the mode is a pointer-only control and needs no key row.
                new VNControlRow("Shift", "ui.game.skip", "ui.help.note_skip_hold", VNCommand.SkipHoldStart),
                new VNControlRow("Ctrl", "ui.game.auto", "ui.help.note_auto", VNCommand.ToggleAuto),
                new VNControlRow("F", "ui.game.fast", "ui.help.note_fast", VNCommand.ToggleFast)),

            new VNControlSection("ui.help.screens",
                new VNControlRow("Esc", "ui.game.menu", "ui.help.note_esc", VNCommand.OpenMenu),
                new VNControlRow("Tab", "ui.game.menu", null, VNCommand.OpenMenu),
                new VNControlRow("H", "ui.game.log", "ui.help.note_log", VNCommand.OpenBacklog),
                new VNControlRow("J", "ui.glossary.title", null, VNCommand.OpenGlossary),
                new VNControlRow("F1", "ui.settings.title", null, VNCommand.OpenSettings),
                // The physical key is the slash; "?" is what it prints with Shift held. The table names the key
                // the input system binds, otherwise the reference teaches a combination nobody programmed.
                new VNControlRow("/", "ui.game.help", "ui.help.note_help", VNCommand.OpenHelp),
                new VNControlRow(".", "ui.game.hide_ui", "ui.help.note_hide", VNCommand.HideUi)),

            new VNControlSection("ui.help.saves",
                new VNControlRow("F5", "ui.save.quicksave", null, VNCommand.QuickSave),
                new VNControlRow("F9", "ui.save.quickload", null, VNCommand.QuickLoad))
        };

        /// <summary>Every section, in reading order.</summary>
        public static VNControlSection[] Sections => SectionsValue;

        /// <summary>Rows shown in the permanent strip along the top-left of the stage, in display order.</summary>
        private static readonly string[] StripKeys = { "Esc", KeySpace, "Shift", "Ctrl", "H", ".", "/" };

        /// <summary>Strip rows looked up from the full table; unknown keys are skipped instead of throwing.</summary>
        public static List<VNControlRow> StripRows()
        {
            var rows = new List<VNControlRow>(StripKeys.Length);
            for (var i = 0; i < StripKeys.Length; i++)
            {
                var found = Find(StripKeys[i]);
                if (found != null) rows.Add(found);
            }
            return rows;
        }

        /// <summary>Row for one key name, or null when the key is not bound.</summary>
        public static VNControlRow Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var sections = SectionsValue;
            for (var s = 0; s < sections.Length; s++)
            {
                var rows = sections[s].rows;
                for (var r = 0; r < rows.Length; r++)
                    if (string.Equals(rows[r].key, key, StringComparison.Ordinal)) return rows[r];
            }
            return null;
        }

        /// <summary>Row that documents a command, used by the menu badges. First match wins.</summary>
        public static VNControlRow FindByCommand(VNCommand command)
        {
            var sections = SectionsValue;
            for (var s = 0; s < sections.Length; s++)
            {
                var rows = sections[s].rows;
                for (var r = 0; r < rows.Length; r++)
                    if (rows[r].command == command) return rows[r];
            }
            return null;
        }

        /// <summary>Resolves a literal or a ui.key.* name into display text for the current language.</summary>
        public static string KeyText(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            return key.StartsWith("ui.", StringComparison.Ordinal) ? UIBuilder.T(key) : key;
        }

        /// <summary>The whole table as one line per row - the log and the smoke report use it.</summary>
        public static string Describe()
        {
            var sb = new System.Text.StringBuilder();
            var sections = SectionsValue;
            for (var s = 0; s < sections.Length; s++)
            {
                sb.Append(sections[s].titleKey);
                var rows = sections[s].rows;
                for (var r = 0; r < rows.Length; r++)
                    sb.Append(" | ").Append(rows[r].key).Append(" = ").Append(rows[r].labelKey);
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
