using UnityEngine;
using UnityEngine.UIElements;

namespace Assets.Scripts.Core.Inventory
{
    /// <summary>
    /// Obrazek na tlacitkach Fill / OF: zdroj -> cil. Ramecek je DesiredCount, vypln je Count.
    /// Kresli se vektorove do contentRect, vola se z generateVisualContent.
    /// </summary>
    internal static class BulkDragIcon
    {
        // Souradnice nize jsou v tomhle platne, na prvek se roztahne se zachovanim pomeru stran.
        private const float Width = 60;
        private const float Height = 40;
        private const float LineWidth = 1.5f;

        private static readonly Color itemsColor = new Color32(255, 181, 102, 255);

        public static void Draw(MeshGenerationContext ctx, PasteMode mode)
        {
            var area = ctx.visualElement.contentRect;
            float scale = Mathf.Min(area.width / Width, area.height / Height);
            if (!(scale > 0))
                return;
            var origin = area.center - new Vector2(Width, Height) * (scale * 0.5f);

            var painter = ctx.painter2D;
            painter.fillColor = itemsColor;
            painter.strokeColor = Color.black;
            painter.lineWidth = LineWidth * scale;

            if (mode == PasteMode.Fill)
            {
                // plny zdroj doplnuje cil, kteremu kus chybi
                DrawBox(2, 2, 16, 36);
                DrawItems(4, 4, 12, 32);
                DrawArrow(22, 38, 12);
                DrawBox(42, 2, 16, 36);
                DrawItems(44, 22, 12, 14);
            }
            else
            {
                // zdroj pretekajici pres ramecek posila prebytek do cile, ktery uz ma dost
                DrawBox(2, 22, 16, 16);
                DrawItems(4, 3, 12, 33);
                DrawArrow(22, 38, 13);
                DrawBox(42, 22, 16, 16);
                DrawItems(44, 24, 12, 12);
            }

            Vector2 P(float x, float y) => origin + new Vector2(x, y) * scale;

            void AddRect(float x, float y, float w, float h)
            {
                painter.BeginPath();
                painter.MoveTo(P(x, y));
                painter.LineTo(P(x + w, y));
                painter.LineTo(P(x + w, y + h));
                painter.LineTo(P(x, y + h));
                painter.ClosePath();
            }

            void DrawBox(float x, float y, float w, float h)
            {
                AddRect(x, y, w, h);
                painter.Stroke();
            }

            void DrawItems(float x, float y, float w, float h)
            {
                AddRect(x, y, w, h);
                painter.Fill();
            }

            void DrawArrow(float x1, float x2, float y)
            {
                const float Head = 4;
                painter.BeginPath();
                painter.MoveTo(P(x1, y));
                painter.LineTo(P(x2, y));
                painter.MoveTo(P(x2 - Head, y - Head));
                painter.LineTo(P(x2, y));
                painter.LineTo(P(x2 - Head, y + Head));
                painter.Stroke();
            }
        }
    }
}
