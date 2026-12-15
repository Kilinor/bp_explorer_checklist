using UnityEngine;
using UnityEngine.UI;

namespace BPChecklist
{
    /// <summary>
    /// Lays children out left to right and wraps onto a new line when the row is full.
    /// Each child gets its preferred width/height; items on a line are vertically centred.
    /// A child with a <see cref="WrapFullLine"/> gets a line of its own, as wide as the layout.
    /// </summary>
    public class WrapLayout : LayoutGroup
    {
        public float spacingX = 14f;
        public float spacingY = 4f;

        public override void CalculateLayoutInputHorizontal()
        {
            base.CalculateLayoutInputHorizontal(); // fills rectChildren
            float min = 0f, pref = 0f;
            for (int i = 0; i < rectChildren.Count; i++)
            {
                var c = rectChildren[i];
                min = Mathf.Max(min, LayoutUtility.GetMinSize(c, 0));
                pref += LayoutUtility.GetPreferredSize(c, 0) + (i > 0 ? spacingX : 0f);
            }
            SetLayoutInputForAxis(min + padding.horizontal, pref + padding.horizontal, -1f, 0);
        }

        public override void CalculateLayoutInputVertical()
        {
            float h = Flow(rectTransform.rect.width, false, 1);
            SetLayoutInputForAxis(h + padding.vertical, h + padding.vertical, -1f, 1);
        }

        public override void SetLayoutHorizontal() { Flow(rectTransform.rect.width, true, 0); }
        public override void SetLayoutVertical()   { Flow(rectTransform.rect.width, true, 1); }

        // reusable scratch buffers (layout passes are frequent; avoid allocating on each one)
        float[] bufX = new float[8], bufW = new float[8], bufH = new float[8], bufLineH = new float[8], bufLineY = new float[8];
        int[] bufLine = new int[8];

        void EnsureCapacity(int n)
        {
            if (bufX.Length >= n) return;
            int size = Mathf.Max(n, bufX.Length * 2);
            bufX = new float[size]; bufW = new float[size]; bufH = new float[size];
            bufLineH = new float[size]; bufLineY = new float[size];
            bufLine = new int[size];
        }

        // Works out which line each child lands on. Returns the total content height.
        // When place is true, positions/sizes the children along the given axis.
        float Flow(float totalWidth, bool place, int axis)
        {
            int n = rectChildren.Count;
            if (n == 0) return 0f;
            EnsureCapacity(n);

            float avail = Mathf.Max(1f, totalWidth - padding.horizontal);
            int cur = 0;
            float x = 0f;
            for (int i = 0; i < n; i++)
            {
                var c = rectChildren[i];
                bool fullLine = c.GetComponent<WrapFullLine>() != null;
                float w = fullLine ? avail : Mathf.Min(LayoutUtility.GetPreferredSize(c, 0), avail);
                float h = LayoutUtility.GetPreferredSize(c, 1);

                if (x > 0f && (fullLine || x + w > avail + 0.01f)) { cur++; x = 0f; }

                bufX[i] = x; bufW[i] = w; bufH[i] = h; bufLine[i] = cur;
                x += w + spacingX;
                if (fullLine) x = avail + 1f; // the next child starts a new line
            }

            int lines = cur + 1;
            for (int l = 0; l < lines; l++) bufLineH[l] = 0f;
            for (int i = 0; i < n; i++) bufLineH[bufLine[i]] = Mathf.Max(bufLineH[bufLine[i]], bufH[i]);

            float y = 0f;
            for (int l = 0; l < lines; l++) { bufLineY[l] = y; y += bufLineH[l] + spacingY; }
            float total = y - spacingY;

            if (place)
            {
                for (int i = 0; i < n; i++)
                {
                    if (axis == 0)
                        SetChildAlongAxis(rectChildren[i], 0, padding.left + bufX[i], bufW[i]);
                    else
                        SetChildAlongAxis(rectChildren[i], 1,
                            padding.top + bufLineY[bufLine[i]] + (bufLineH[bufLine[i]] - bufH[i]) * 0.5f, bufH[i]);
                }
            }
            return total;
        }
    }
}
