using UnityEngine;

namespace Resonance.Art
{
    /// <summary>
    /// Spec v2 §4 — the single Signalis-style palette for COMBAT/EXPEDITION UI.
    /// Dark sci-fi: coal-black base, cold steel structure, muted burgundy accent,
    /// red strictly reserved for danger/HP-low. No neon anywhere.
    /// Screens must take colors from here instead of hardcoding them, so a retune is one file.
    /// These are the exact colors the placeholder art (UiPlaceholderGenerator) is painted with.
    /// </summary>
    public static class UiPalette
    {
        // основа
        public static readonly Color Bg       = C(20, 22, 26);   // угольно-чёрный
        public static readonly Color BgDeep   = C(12, 13, 16);   // затемнение/модалка
        public static readonly Color Panel    = C(28, 31, 37);   // поле панели
        // конструкция
        public static readonly Color Steel    = C(58, 64, 72);   // стальной каркас
        public static readonly Color SteelHi  = C(92, 100, 110); // фаска/линия
        public static readonly Color Line     = C(40, 44, 50);   // разделители
        // текст
        public static readonly Color Text     = C(196, 198, 202); // холодный белый
        public static readonly Color TextDim  = C(128, 133, 141);
        public static readonly Color TextFaint= C(84, 89, 97);
        // акценты
        public static readonly Color Accent   = C(110, 36, 49);  // приглушённый бордовый
        public static readonly Color Danger   = C(166, 44, 48);  // красный — только опасность/HP
        public static readonly Color Caution  = C(176, 140, 74); // охристый — предупреждение, выбор ходящего
        public static readonly Color AllyPick = C(74, 108, 152); // пыльно-синий — законная цель/союзник
        public static readonly Color Ok       = C(72, 122, 86);  // приглушённый зелёный — успех
        public static readonly Color Disabled = C(52, 55, 61);   // неактивная плашка

        static Color C(int r, int g, int b) { return new Color(r / 255f, g / 255f, b / 255f, 1f); }
    }
}
