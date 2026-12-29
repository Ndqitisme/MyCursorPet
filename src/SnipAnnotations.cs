using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

// Phase 1 V2 Non-Destructive Vector & Privacy Annotation Engine
// Strictly C# 5 (.NET Framework 4.x csc.exe /warn:4 /unsafe), zero collisions with legacy SnipTools.cs.

public enum SnipItemHandleKind
{
    None = 0,
    Start = 1,
    End = 2,
    Control = 3,
    TopLeft = 4,
    Top = 5,
    TopRight = 6,
    Right = 7,
    BottomRight = 8,
    Bottom = 9,
    BottomLeft = 10,
    Left = 11
}

public sealed class SnipAnnotationEngineV2 : ISnipAnnotationStore, IDisposable
{
    readonly List<SnipAnnotationItem> items = new List<SnipAnnotationItem>();
    readonly Stack<SnipUndoSnapshot> undoStack = new Stack<SnipUndoSnapshot>();
    readonly Stack<SnipUndoSnapshot> redoStack = new Stack<SnipUndoSnapshot>();

    int nextItemId = 1;
    int nextStepNumber = 1;
    int privacyVersion = 1;
    int privacyCacheRebuildCount;

    // 4K-safe privacy layer cache (rebuilt ONLY when privacy items or source crop change)
    Bitmap cachedPrivacyLayer;
    Bitmap cachedSourceRef;
    Rectangle cachedSourceClip;
    int cachedPrivacyVersion = -1;

    // Precomputed grid-aligned mosaic block cache for fast BrushMosaic & RectMosaic
    uint[] cachedMosaicBlocks;
    int cachedMosaicCols;
    int cachedMosaicRows;
    int cachedMosaicBlockSize;
    int cachedMosaicVersion = -1;
    Bitmap cachedMosaicSourceRef;
    Rectangle cachedMosaicClip;

    // Reusable working buffer & 1-channel mask for interactive privacy drafts (zero LOH churn per move)
    Bitmap draftPrivacyLayer;
    SnipAnnotationItem activeDraftRef;
    int draftBrushStampedPoints;
    Rectangle draftLastDirtyRoi;
    byte[] draftBrushMask;
    int draftMaskW;
    int draftMaskH;

    // Reusable scratch buffers for separable box Gaussian blur (avoid repeated allocations)
    byte[] blurBufA;
    byte[] blurBufB;

    bool disposed;

    public int Count { get { return items.Count; } }
    public bool CanUndo { get { return undoStack.Count > 0; } }
    public bool CanRedo { get { return redoStack.Count > 0; } }
    public int NextStepNumber { get { return nextStepNumber; } }
    public int PrivacyCacheRebuildCount { get { return privacyCacheRebuildCount; } }

    public bool HasCommittedPrivacyItems
    {
        get
        {
            for (int i = 0; i < items.Count; i++)
                if (items[i].IsPrivacyKind()) return true;
            return false;
        }
    }

    public SnipAnnotationItem GetAt(int index)
    {
        return items[index];
    }

    public SnipUndoSnapshot CaptureSnapshot(Rectangle selectionRect)
    {
        var snap = new SnipUndoSnapshot
        {
            SelectionRect = selectionRect,
            NextStepNumber = nextStepNumber
        };
        for (int i = 0; i < items.Count; i++)
            snap.Items.Add(items[i].Clone());
        return snap;
    }

    public void PushPrebuiltSnapshot(SnipUndoSnapshot snapshot)
    {
        if (snapshot == null) return;
        undoStack.Push(snapshot.Clone());
        redoStack.Clear();
    }

    public void PushUndoSnapshot(Rectangle selectionRect)
    {
        undoStack.Push(CaptureSnapshot(selectionRect));
        redoStack.Clear();
    }

    public void Add(SnipAnnotationItem item, Rectangle selectionRect)
    {
        if (item == null) return;
        PushUndoSnapshot(selectionRect);
        if (item.Id <= 0) item.Id = nextItemId++;
        if (item.Kind == SnipAnnotationKind.StepNumber)
        {
            if (item.StepNum <= 0) item.StepNum = nextStepNumber++;
            else if (item.StepNum >= nextStepNumber) nextStepNumber = item.StepNum + 1;
        }
        items.Add(item);
        if (item.IsPrivacyKind()) InvalidatePrivacyCache();
    }

    public void RemoveAt(int index, Rectangle selectionRect)
    {
        if (index < 0 || index >= items.Count) return;
        PushUndoSnapshot(selectionRect);
        bool wasPrivacy = items[index].IsPrivacyKind();
        items.RemoveAt(index);
        RecalcNextStep();
        if (wasPrivacy) InvalidatePrivacyCache();
    }

    public void Clear(Rectangle selectionRect)
    {
        if (items.Count == 0) return;
        PushUndoSnapshot(selectionRect);
        bool hadPrivacy = HasCommittedPrivacyItems;
        items.Clear();
        nextStepNumber = 1;
        if (hadPrivacy) InvalidatePrivacyCache();
    }

    public void ResetSession()
    {
        items.Clear();
        undoStack.Clear();
        redoStack.Clear();
        nextStepNumber = 1;
        activeDraftRef = null;
        draftBrushStampedPoints = 0;
        draftLastDirtyRoi = Rectangle.Empty;
        InvalidatePrivacyCache();
        ReleaseCachedBitmaps();
    }

    public void ResetStepNumber(int startAt)
    {
        nextStepNumber = Math.Max(1, startAt);
    }

    public void OffsetAll(float dx, float dy)
    {
        if (Math.Abs(dx) < 0.0001f && Math.Abs(dy) < 0.0001f) return;
        bool anyPrivacy = false;
        for (int i = 0; i < items.Count; i++)
        {
            items[i].Offset(dx, dy);
            if (items[i].IsPrivacyKind()) anyPrivacy = true;
        }
        if (anyPrivacy) InvalidatePrivacyCache();
    }

    public bool Undo(ref Rectangle selectionRect)
    {
        if (undoStack.Count == 0) return false;
        bool hadPrivacy = HasCommittedPrivacyItems;
        redoStack.Push(CaptureSnapshot(selectionRect));
        SnipUndoSnapshot prev = undoStack.Pop();
        RestoreSnapshot(prev, ref selectionRect);
        if (hadPrivacy || HasCommittedPrivacyItems) InvalidatePrivacyCache();
        return true;
    }

    public bool Redo(ref Rectangle selectionRect)
    {
        if (redoStack.Count == 0) return false;
        bool hadPrivacy = HasCommittedPrivacyItems;
        undoStack.Push(CaptureSnapshot(selectionRect));
        SnipUndoSnapshot next = redoStack.Pop();
        RestoreSnapshot(next, ref selectionRect);
        if (hadPrivacy || HasCommittedPrivacyItems) InvalidatePrivacyCache();
        return true;
    }

    void RestoreSnapshot(SnipUndoSnapshot snap, ref Rectangle selectionRect)
    {
        items.Clear();
        if (snap.Items != null)
        {
            for (int i = 0; i < snap.Items.Count; i++)
                items.Add(snap.Items[i].Clone());
        }
        if (snap.SelectionRect.Width > 0 && snap.SelectionRect.Height > 0)
            selectionRect = snap.SelectionRect;
        nextStepNumber = Math.Max(1, snap.NextStepNumber);
        RecalcNextStep();
    }

    void RecalcNextStep()
    {
        int maxStep = 0;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Kind == SnipAnnotationKind.StepNumber && items[i].StepNum > maxStep)
                maxStep = items[i].StepNum;
        }
        if (nextStepNumber <= maxStep) nextStepNumber = maxStep + 1;
        else if (maxStep == 0 && items.Count == 0) nextStepNumber = 1;
    }

    public void InvalidatePrivacyCache()
    {
        privacyVersion++;
        activeDraftRef = null;
        draftBrushStampedPoints = 0;
        draftLastDirtyRoi = Rectangle.Empty;
    }

    // ===================== GEOMETRY & HIT-TESTING =====================

    public int HitTestWithDpi(PointF imagePt, float dpi)
    {
        float d = Math.Max(0.75f, dpi);
        return HitTest(imagePt, 7f * d);
    }

    public int HitTest(PointF imagePt, float hitRadiusPx)
    {
        float tolBase = Math.Max(4f, hitRadiusPx);
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (HitTestItem(items[i], imagePt, tolBase))
                return i;
        }
        return -1;
    }

    static bool HitTestItem(SnipAnnotationItem it, PointF pt, float tolBase)
    {
        float sw = Math.Max(1.5f, it.StrokeWidth);
        float edgeTol = tolBase + sw * 0.5f;

        switch (it.Kind)
        {
            case SnipAnnotationKind.Rect:
            {
                RectangleF r = MakeNormalizedRect(it.Start, it.End);
                if (r.Width < 1f && r.Height < 1f) return false;
                if (!InflatedContains(r, pt, edgeTol)) return false;
                float dTop = DistPointToSegment(pt, new PointF(r.Left, r.Top), new PointF(r.Right, r.Top));
                float dBot = DistPointToSegment(pt, new PointF(r.Left, r.Bottom), new PointF(r.Right, r.Bottom));
                float dLeft = DistPointToSegment(pt, new PointF(r.Left, r.Top), new PointF(r.Left, r.Bottom));
                float dRight = DistPointToSegment(pt, new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom));
                float minD = Math.Min(Math.Min(dTop, dBot), Math.Min(dLeft, dRight));
                return minD <= edgeTol;
            }
            case SnipAnnotationKind.RoundRect:
            {
                RectangleF r = MakeNormalizedRect(it.Start, it.End);
                if (r.Width < 1f && r.Height < 1f) return false;
                if (!InflatedContains(r, pt, edgeTol)) return false;
                float rad = GetRoundRectRadius(r);
                return DistToRoundRectPerimeter(pt, r, rad) <= edgeTol;
            }
            case SnipAnnotationKind.Ellipse:
            {
                RectangleF r = MakeNormalizedRect(it.Start, it.End);
                if (r.Width < 1f && r.Height < 1f) return false;
                if (!InflatedContains(r, pt, edgeTol)) return false;
                return DistToEllipsePerimeter(pt, r) <= edgeTol;
            }
            case SnipAnnotationKind.Line:
            {
                return DistPointToSegment(pt, it.Start, it.End) <= edgeTol;
            }
            case SnipAnnotationKind.Arrow:
            {
                if (DistPointToSegment(pt, it.Start, it.End) <= edgeTol) return true;
                float headLen = Math.Max(13f, sw * 4.0f);
                return Dist(pt, it.End) <= headLen * 0.65f + tolBase * 0.4f;
            }
            case SnipAnnotationKind.CurvedArrow:
            {
                PointF ctrl = GetCurvedArrowControlPoint(it);
                float minD = DistToQuadraticBezier(pt, it.Start, ctrl, it.End, 24);
                if (minD <= edgeTol) return true;
                float headLen = Math.Max(13f, sw * 4.0f);
                return Dist(pt, it.End) <= headLen * 0.65f + tolBase * 0.4f;
            }
            case SnipAnnotationKind.Freehand:
            case SnipAnnotationKind.Highlighter:
            {
                if (it.Points == null || it.Points.Count == 0) return false;
                float halfW = (it.Kind == SnipAnnotationKind.Highlighter)
                    ? Math.Max(14f, sw * 4.5f) * 0.5f
                    : sw * 0.5f;
                float hitR = tolBase + halfW;
                return DistToPolyline(pt, it.Points) <= hitR;
            }
            case SnipAnnotationKind.BrushMosaic:
            {
                if (it.Points == null || it.Points.Count == 0) return false;
                float rad = Math.Max(6f, it.BrushRadius);
                return DistToPolyline(pt, it.Points) <= rad + Math.Max(3f, tolBase * 0.4f);
            }
            case SnipAnnotationKind.RectMosaic:
            case SnipAnnotationKind.RectBlur:
            case SnipAnnotationKind.RectBlackout:
            {
                RectangleF r = MakeNormalizedRect(it.Start, it.End);
                return InflatedContains(r, pt, Math.Max(4f, tolBase * 0.5f));
            }
            case SnipAnnotationKind.StepNumber:
            {
                float rad = GetStepBadgeRadius(it);
                if (Dist(pt, it.Start) <= rad + Math.Max(4f, tolBase * 0.5f)) return true;
                if (Dist(it.Start, it.End) > rad + 4f)
                    return DistPointToSegment(pt, it.Start, it.End) <= edgeTol;
                return false;
            }
            case SnipAnnotationKind.TextOutlined:
            case SnipAnnotationKind.TextCard:
            {
                RectangleF tb = GetItemBounds(it);
                return InflatedContains(tb, pt, Math.Max(4f, tolBase * 0.5f));
            }
            default:
                return false;
        }
    }

    public SnipItemHandleKind HitTestItemHandle(int itemIndex, PointF imagePt, float dpi)
    {
        if (itemIndex < 0 || itemIndex >= items.Count) return SnipItemHandleKind.None;
        SnipAnnotationItem it = items[itemIndex];
        float hitR = Math.Max(7f, 8.5f * Math.Max(0.75f, dpi));
        float hitR2 = hitR * hitR;

        if (it.Kind == SnipAnnotationKind.Line || it.Kind == SnipAnnotationKind.Arrow)
        {
            if (DistSq(imagePt, it.End) <= hitR2) return SnipItemHandleKind.End;
            if (DistSq(imagePt, it.Start) <= hitR2) return SnipItemHandleKind.Start;
            return SnipItemHandleKind.None;
        }
        if (it.Kind == SnipAnnotationKind.CurvedArrow)
        {
            PointF mid = GetCurvedArrowMidpoint(it);
            if (DistSq(imagePt, mid) <= hitR2) return SnipItemHandleKind.Control;
            if (DistSq(imagePt, it.End) <= hitR2) return SnipItemHandleKind.End;
            if (DistSq(imagePt, it.Start) <= hitR2) return SnipItemHandleKind.Start;
            return SnipItemHandleKind.None;
        }
        if (it.Kind == SnipAnnotationKind.StepNumber)
        {
            if (Dist(it.Start, it.End) > 6f && DistSq(imagePt, it.End) <= hitR2)
                return SnipItemHandleKind.End;
            return SnipItemHandleKind.None;
        }
        if (IsRectBackedKind(it.Kind))
        {
            RectangleF r = MakeNormalizedRect(it.Start, it.End);
            PointF[] pts = GetRectHandleCenters(r);
            SnipItemHandleKind[] kinds =
            {
                SnipItemHandleKind.TopLeft, SnipItemHandleKind.Top, SnipItemHandleKind.TopRight,
                SnipItemHandleKind.Right, SnipItemHandleKind.BottomRight, SnipItemHandleKind.Bottom,
                SnipItemHandleKind.BottomLeft, SnipItemHandleKind.Left
            };
            for (int i = 0; i < pts.Length; i++)
                if (DistSq(imagePt, pts[i]) <= hitR2) return kinds[i];
        }
        return SnipItemHandleKind.None;
    }

    public void ApplyItemHandleDrag(int itemIndex, SnipItemHandleKind handle, PointF newImagePt, bool shiftConstrain)
    {
        if (itemIndex < 0 || itemIndex >= items.Count || handle == SnipItemHandleKind.None) return;
        SnipAnnotationItem it = items[itemIndex];

        if (handle == SnipItemHandleKind.Start)
        {
            PointF pt = shiftConstrain ? ApplyShiftConstraint(it.Kind, it.End, newImagePt) : newImagePt;
            it.Start = pt;
            if (it.IsPrivacyKind()) InvalidatePrivacyCache();
            return;
        }
        if (handle == SnipItemHandleKind.End)
        {
            PointF pt = shiftConstrain ? ApplyShiftConstraint(it.Kind, it.Start, newImagePt) : newImagePt;
            it.End = pt;
            if (it.IsPrivacyKind()) InvalidatePrivacyCache();
            return;
        }
        if (handle == SnipItemHandleKind.Control && it.Kind == SnipAnnotationKind.CurvedArrow)
        {
            // Keep bend handle directly ON the Bezier curve at t = 0.5:
            // B(0.5) = 0.25*P0 + 0.5*Q + 0.25*P2 => Q = 2*M - 0.5*(P0 + P2)
            float qx = 2f * newImagePt.X - 0.5f * (it.Start.X + it.End.X);
            float qy = 2f * newImagePt.Y - 0.5f * (it.Start.Y + it.End.Y);
            it.ControlPoint = new PointF(qx, qy);
            it.HasCustomControlPoint = true;
            return;
        }

        if (IsRectBackedKind(it.Kind))
        {
            RectangleF r = MakeNormalizedRect(it.Start, it.End);
            float l = r.Left, t = r.Top, ri = r.Right, b = r.Bottom;
            switch (handle)
            {
                case SnipItemHandleKind.TopLeft: l = newImagePt.X; t = newImagePt.Y; break;
                case SnipItemHandleKind.Top: t = newImagePt.Y; break;
                case SnipItemHandleKind.TopRight: ri = newImagePt.X; t = newImagePt.Y; break;
                case SnipItemHandleKind.Right: ri = newImagePt.X; break;
                case SnipItemHandleKind.BottomRight: ri = newImagePt.X; b = newImagePt.Y; break;
                case SnipItemHandleKind.Bottom: b = newImagePt.Y; break;
                case SnipItemHandleKind.BottomLeft: l = newImagePt.X; b = newImagePt.Y; break;
                case SnipItemHandleKind.Left: l = newImagePt.X; break;
            }
            if (shiftConstrain && (handle == SnipItemHandleKind.TopLeft || handle == SnipItemHandleKind.TopRight
                || handle == SnipItemHandleKind.BottomRight || handle == SnipItemHandleKind.BottomLeft))
            {
                float ax = (handle == SnipItemHandleKind.TopLeft || handle == SnipItemHandleKind.BottomLeft) ? ri : l;
                float ay = (handle == SnipItemHandleKind.TopLeft || handle == SnipItemHandleKind.TopRight) ? b : t;
                PointF constrained = ApplyShiftConstraint(SnipAnnotationKind.Rect, new PointF(ax, ay), newImagePt);
                it.Start = new PointF(ax, ay);
                it.End = constrained;
            }
            else
            {
                it.Start = new PointF(Math.Min(l, ri), Math.Min(t, b));
                it.End = new PointF(Math.Max(l, ri), Math.Max(t, b));
            }
            if (it.IsPrivacyKind()) InvalidatePrivacyCache();
        }
    }

    public static Cursor CursorForItemHandle(SnipItemHandleKind handle)
    {
        switch (handle)
        {
            case SnipItemHandleKind.TopLeft:
            case SnipItemHandleKind.BottomRight:
                return Cursors.SizeNWSE;
            case SnipItemHandleKind.TopRight:
            case SnipItemHandleKind.BottomLeft:
                return Cursors.SizeNESW;
            case SnipItemHandleKind.Top:
            case SnipItemHandleKind.Bottom:
                return Cursors.SizeNS;
            case SnipItemHandleKind.Left:
            case SnipItemHandleKind.Right:
                return Cursors.SizeWE;
            case SnipItemHandleKind.Start:
            case SnipItemHandleKind.End:
            case SnipItemHandleKind.Control:
                return Cursors.Hand;
            default:
                return Cursors.Default;
        }
    }

    public static PointF ApplyShiftConstraint(SnipAnnotationKind kind, PointF start, PointF end)
    {
        float dx = end.X - start.X;
        float dy = end.Y - start.Y;
        if (kind == SnipAnnotationKind.Rect || kind == SnipAnnotationKind.RoundRect
            || kind == SnipAnnotationKind.Ellipse || kind == SnipAnnotationKind.RectMosaic
            || kind == SnipAnnotationKind.RectBlur || kind == SnipAnnotationKind.RectBlackout)
        {
            float side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            float sx = dx >= 0f ? 1f : -1f;
            float sy = dy >= 0f ? 1f : -1f;
            return new PointF(start.X + sx * side, start.Y + sy * side);
        }
        if (kind == SnipAnnotationKind.Line || kind == SnipAnnotationKind.Arrow
            || kind == SnipAnnotationKind.CurvedArrow || kind == SnipAnnotationKind.StepNumber)
        {
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.001f) return end;
            double angle = Math.Atan2(dy, dx);
            double step = Math.PI / 4.0; // 45 degrees
            double snapped = Math.Round(angle / step) * step;
            return new PointF(
                start.X + (float)(Math.Cos(snapped) * len),
                start.Y + (float)(Math.Sin(snapped) * len));
        }
        return end;
    }

    public static PointF GetCurvedArrowControlPoint(SnipAnnotationItem it)
    {
        if (it.HasCustomControlPoint) return it.ControlPoint;
        float dx = it.End.X - it.Start.X;
        float dy = it.End.Y - it.Start.Y;
        float len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < 1f) return new PointF((it.Start.X + it.End.X) * 0.5f, (it.Start.Y + it.End.Y) * 0.5f);
        float bend = Math.Min(56f, len * 0.28f);
        return new PointF(
            (it.Start.X + it.End.X) * 0.5f - (dy / len) * bend,
            (it.Start.Y + it.End.Y) * 0.5f + (dx / len) * bend);
    }

    public static PointF GetCurvedArrowMidpoint(SnipAnnotationItem it)
    {
        PointF q = GetCurvedArrowControlPoint(it);
        return new PointF(
            0.25f * it.Start.X + 0.5f * q.X + 0.25f * it.End.X,
            0.25f * it.Start.Y + 0.5f * q.Y + 0.25f * it.End.Y);
    }

    public static RectangleF GetItemBounds(SnipAnnotationItem it)
    {
        if (it == null) return RectangleF.Empty;
        if (it.Kind == SnipAnnotationKind.Freehand || it.Kind == SnipAnnotationKind.Highlighter || it.Kind == SnipAnnotationKind.BrushMosaic)
        {
            if (it.Points == null || it.Points.Count == 0) return RectangleF.Empty;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < it.Points.Count; i++)
            {
                PointF p = it.Points[i];
                if (p.X < x0) x0 = p.X;
                if (p.X > x1) x1 = p.X;
                if (p.Y < y0) y0 = p.Y;
                if (p.Y > y1) y1 = p.Y;
            }
            float pad = it.Kind == SnipAnnotationKind.BrushMosaic
                ? Math.Max(6f, it.BrushRadius)
                : (it.Kind == SnipAnnotationKind.Highlighter ? Math.Max(14f, it.StrokeWidth * 4.5f) * 0.5f : Math.Max(4f, it.StrokeWidth));
            return RectangleF.FromLTRB(x0 - pad, y0 - pad, x1 + pad, y1 + pad);
        }
        if (it.Kind == SnipAnnotationKind.CurvedArrow)
        {
            PointF mid = GetCurvedArrowMidpoint(it);
            float x0 = Math.Min(Math.Min(it.Start.X, it.End.X), mid.X);
            float y0 = Math.Min(Math.Min(it.Start.Y, it.End.Y), mid.Y);
            float x1 = Math.Max(Math.Max(it.Start.X, it.End.X), mid.X);
            float y1 = Math.Max(Math.Max(it.Start.Y, it.End.Y), mid.Y);
            return RectangleF.FromLTRB(x0 - 8f, y0 - 8f, x1 + 8f, y1 + 8f);
        }
        if (it.Kind == SnipAnnotationKind.StepNumber)
        {
            float r = GetStepBadgeRadius(it);
            float x0 = Math.Min(it.Start.X - r, it.End.X - 6f);
            float y0 = Math.Min(it.Start.Y - r, it.End.Y - 6f);
            float x1 = Math.Max(it.Start.X + r, it.End.X + 6f);
            float y1 = Math.Max(it.Start.Y + r, it.End.Y + 6f);
            return RectangleF.FromLTRB(x0, y0, x1, y1);
        }
        if (it.IsTextKind())
        {
            return MeasureTextItemBounds(it);
        }
        return MakeNormalizedRect(it.Start, it.End);
    }

    static RectangleF MeasureTextItemBounds(SnipAnnotationItem it)
    {
        float fpx = Math.Max(12f, it.FontSize > 1f ? it.FontSize : 22f);
        string txt = string.IsNullOrEmpty(it.Text) ? "A" : it.Text;
        string fam = string.IsNullOrEmpty(it.FontFamily) ? "Segoe UI" : it.FontFamily;
        try
        {
            using (var bmp = new Bitmap(1, 1, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            using (var f = CreateTextFont(fam, fpx))
            using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                SizeF sz = g.MeasureString(txt, f, PointF.Empty, sf);
                float padX = it.Kind == SnipAnnotationKind.TextCard ? 10f : 4f;
                float padY = it.Kind == SnipAnnotationKind.TextCard ? 6f : 3f;
                return new RectangleF(it.Start.X, it.Start.Y, Math.Max(24f, sz.Width + padX * 2f), Math.Max(fpx * 1.25f, sz.Height + padY * 2f));
            }
        }
        catch (Exception)
        {
            return new RectangleF(it.Start.X, it.Start.Y, Math.Max(64f, txt.Length * fpx * 0.6f + 20f), fpx * 1.4f + 12f);
        }
    }

    // ===================== HIGH-PERFORMANCE 4K PRIVACY CACHING =====================

    public Bitmap EnsurePrivacyLayer(Bitmap sourceFull, Rectangle sourceClip)
    {
        if (sourceFull == null) return null;
        Rectangle clip = Rectangle.Intersect(sourceClip, new Rectangle(0, 0, sourceFull.Width, sourceFull.Height));
        if (clip.Width <= 0 || clip.Height <= 0) return null;

        if (cachedPrivacyLayer != null
            && cachedSourceRef == sourceFull
            && cachedSourceClip == clip
            && cachedPrivacyVersion == privacyVersion)
        {
            return cachedPrivacyLayer;
        }

        // Rebuild cached privacy layer ONLY when committed privacy items or source crop actually changed!
        bool needRealloc = cachedPrivacyLayer == null
            || cachedPrivacyLayer.Width != clip.Width
            || cachedPrivacyLayer.Height != clip.Height;
        if (needRealloc)
        {
            if (cachedPrivacyLayer != null) cachedPrivacyLayer.Dispose();
            cachedPrivacyLayer = new Bitmap(clip.Width, clip.Height, PixelFormat.Format32bppPArgb);
        }

        CopyBitmapRegionFast(sourceFull, clip, cachedPrivacyLayer, Point.Empty);

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].IsPrivacyKind())
            {
                ApplyPrivacyItem(cachedPrivacyLayer, items[i], sourceFull, clip);
                if (items[i].Kind == SnipAnnotationKind.RectBlackout || items[i].Kind == SnipAnnotationKind.RectBlur
                    || items[i].Kind == SnipAnnotationKind.RectMosaic)
                    cachedMosaicVersion = -1;
            }
        }

        cachedSourceRef = sourceFull;
        cachedSourceClip = clip;
        cachedPrivacyVersion = privacyVersion;
        privacyCacheRebuildCount++;
        return cachedPrivacyLayer;
    }

    // Direct-to-Graphics render: ZERO 4K Bitmap clone/allocation on non-privacy drags!
    public void RenderOntoGraphics(
        Graphics g,
        Bitmap sourceFull,
        Rectangle sourceClip,
        Rectangle destRect,
        SnipAnnotationItem activeDraft,
        int selectedIndex,
        int hiddenIndex,
        float dpi,
        bool drawBaseWhenNoPrivacy)
    {
        if (g == null || sourceFull == null || destRect.Width <= 0 || destRect.Height <= 0) return;
        Rectangle clip = Rectangle.Intersect(sourceClip, new Rectangle(0, 0, sourceFull.Width, sourceFull.Height));
        if (clip.Width <= 0 || clip.Height <= 0) return;

        bool draftIsPrivacy = activeDraft != null && activeDraft.IsPrivacyKind();
        bool needPrivacyBase = HasCommittedPrivacyItems || draftIsPrivacy;

        if (needPrivacyBase)
        {
            Bitmap baseLayer = EnsurePrivacyLayer(sourceFull, clip);
            Bitmap drawBmp = baseLayer;
            if (draftIsPrivacy)
                drawBmp = UpdateDraftPrivacyLayer(baseLayer, activeDraft, sourceFull, clip);
            else
                activeDraftRef = null;

            if (drawBmp != null)
                BlitBaseFast(g, drawBmp, new Rectangle(0, 0, drawBmp.Width, drawBmp.Height), destRect);
        }
        else
        {
            activeDraftRef = null;
            if (drawBaseWhenNoPrivacy)
                BlitBaseFast(g, sourceFull, clip, destRect);
        }

        // Draw non-privacy vector annotations directly onto g in image-local coordinates
        GraphicsState saved = g.Save();
        try
        {
            g.SetClip(destRect, CombineMode.Intersect);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float sx = destRect.Width / (float)Math.Max(1, clip.Width);
            float sy = destRect.Height / (float)Math.Max(1, clip.Height);
            g.TranslateTransform(destRect.X, destRect.Y);
            if (Math.Abs(sx - 1f) > 0.0001f || Math.Abs(sy - 1f) > 0.0001f)
                g.ScaleTransform(sx, sy);

            float invScale = 1f / Math.Max(0.15f, Math.Min(sx, sy));
            float uiDpi = Math.Max(0.75f, dpi) * invScale;

            for (int i = 0; i < items.Count; i++)
            {
                if (i == hiddenIndex) continue;
                DrawVectorItem(g, items[i], i == selectedIndex, uiDpi);
            }
            if (activeDraft != null && !draftIsPrivacy)
                DrawVectorItem(g, activeDraft, false, uiDpi);
            else if (draftIsPrivacy && activeDraft != null && activeDraft.Kind != SnipAnnotationKind.BrushMosaic)
                DrawPrivacyDraftOutline(g, activeDraft, uiDpi);
        }
        finally
        {
            g.Restore(saved);
        }
    }

    static void BlitBaseFast(Graphics g, Bitmap bmp, Rectangle srcRect, Rectangle destRect)
    {
        CompositingMode prevComp = g.CompositingMode;
        InterpolationMode prevInterp = g.InterpolationMode;
        g.CompositingMode = CompositingMode.SourceCopy;
        if (destRect.Width == srcRect.Width && destRect.Height == srcRect.Height)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            RectangleF clipF = g.ClipBounds;
            Rectangle vis = Rectangle.Intersect(destRect, Rectangle.Ceiling(clipF));
            if (vis.Width > 0 && vis.Height > 0 && vis != destRect)
            {
                Rectangle subSrc = new Rectangle(srcRect.X + (vis.X - destRect.X), srcRect.Y + (vis.Y - destRect.Y), vis.Width, vis.Height);
                g.DrawImage(bmp, vis, subSrc, GraphicsUnit.Pixel);
            }
            else if (srcRect.X == 0 && srcRect.Y == 0 && srcRect.Width == bmp.Width && srcRect.Height == bmp.Height)
            {
                g.DrawImageUnscaled(bmp, destRect.X, destRect.Y);
            }
            else
            {
                g.DrawImage(bmp, destRect, srcRect, GraphicsUnit.Pixel);
            }
        }
        else
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(bmp, destRect, srcRect, GraphicsUnit.Pixel);
        }
        g.InterpolationMode = prevInterp;
        g.CompositingMode = prevComp;
    }

    public Bitmap RenderComposite(Bitmap source, SnipAnnotationItem activeDraft, int selectedIndex, float dpi)
    {
        if (source == null) return null;
        return RenderCompositeRegion(source, new Rectangle(0, 0, source.Width, source.Height), activeDraft, selectedIndex, dpi);
    }

    public Bitmap RenderCompositeRegion(Bitmap sourceFull, Rectangle sourceClip, SnipAnnotationItem activeDraft, int selectedIndex, float dpi)
    {
        if (sourceFull == null) return null;
        Rectangle clip = Rectangle.Intersect(sourceClip, new Rectangle(0, 0, sourceFull.Width, sourceFull.Height));
        if (clip.Width <= 0 || clip.Height <= 0) return null;

        var dst = new Bitmap(clip.Width, clip.Height, PixelFormat.Format32bppArgb);
        if (HasCommittedPrivacyItems)
        {
            Bitmap priv = EnsurePrivacyLayer(sourceFull, clip);
            CopyBitmapRegionFast(priv, new Rectangle(0, 0, priv.Width, priv.Height), dst, Point.Empty);
        }
        else
        {
            CopyBitmapRegionFast(sourceFull, clip, dst, Point.Empty);
        }

        if (activeDraft != null && activeDraft.IsPrivacyKind())
            ApplyPrivacyItem(dst, activeDraft, sourceFull, clip);

        using (var g = Graphics.FromImage(dst))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float uiDpi = Math.Max(0.75f, dpi);
            for (int i = 0; i < items.Count; i++)
                DrawVectorItem(g, items[i], i == selectedIndex, uiDpi);
            if (activeDraft != null && !activeDraft.IsPrivacyKind())
                DrawVectorItem(g, activeDraft, false, uiDpi);
        }
        return dst;
    }

    Bitmap UpdateDraftPrivacyLayer(Bitmap basePrivacy, SnipAnnotationItem draft, Bitmap sourceFull, Rectangle clip)
    {
        int w = basePrivacy.Width;
        int h = basePrivacy.Height;
        bool realloc = draftPrivacyLayer == null || draftPrivacyLayer.Width != w || draftPrivacyLayer.Height != h;
        if (realloc)
        {
            if (draftPrivacyLayer != null) draftPrivacyLayer.Dispose();
            draftPrivacyLayer = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            activeDraftRef = null;
        }

        bool isNewDraft = activeDraftRef != draft;
        if (isNewDraft)
        {
            CopyBitmapRegionFast(basePrivacy, new Rectangle(0, 0, w, h), draftPrivacyLayer, Point.Empty);
            activeDraftRef = draft;
            draftBrushStampedPoints = 0;
            draftLastDirtyRoi = Rectangle.Empty;

            if (draft.Kind == SnipAnnotationKind.BrushMosaic)
            {
                EnsureDraftBrushMask(w, h);
                Array.Clear(draftBrushMask, 0, w * h);
            }
        }

        if (draft.Kind == SnipAnnotationKind.BrushMosaic)
        {
            if (draft.Points != null && draft.Points.Count > 0)
            {
                int blockSize = GetMosaicBlockSize(draft);
                EnsureMosaicBlockBuffer(basePrivacy, sourceFull, clip, blockSize);

                float rad = Math.Max(6f, draft.BrushRadius);
                int startIdx = Math.Max(0, draftBrushStampedPoints - 1);
                Rectangle dirty = Rectangle.Empty;

                if (draft.Points.Count == 1 && draftBrushStampedPoints == 0)
                {
                    dirty = StampCapsuleToMask(draftBrushMask, w, h, draft.Points[0], draft.Points[0], rad);
                }
                else
                {
                    for (int i = Math.Max(1, startIdx + 1); i < draft.Points.Count; i++)
                    {
                        Rectangle segR = StampCapsuleToMask(draftBrushMask, w, h, draft.Points[i - 1], draft.Points[i], rad);
                        if (!segR.IsEmpty)
                            dirty = dirty.IsEmpty ? segR : Rectangle.Union(dirty, segR);
                    }
                }
                draftBrushStampedPoints = draft.Points.Count;

                if (!dirty.IsEmpty)
                    CompositeMaskedMosaicRect(draftPrivacyLayer, draftBrushMask, w, dirty, cachedMosaicBlocks, cachedMosaicCols, blockSize);
            }
            return draftPrivacyLayer;
        }

        // Rectangular privacy draft (RectMosaic / RectBlur / RectBlackout):
        // Restore ONLY the previous draft ROI from basePrivacy (never re-copy the full 4K image!), then apply new ROI!
        if (!draftLastDirtyRoi.IsEmpty)
        {
            Rectangle restoreR = Rectangle.Intersect(draftLastDirtyRoi, new Rectangle(0, 0, w, h));
            if (restoreR.Width > 0 && restoreR.Height > 0)
                CopyBitmapRegionFast(basePrivacy, restoreR, draftPrivacyLayer, restoreR.Location);
        }

        Rectangle newRoi = GetClampedPrivacyRoi(draft, w, h);
        if (newRoi.Width > 1 && newRoi.Height > 1)
            ApplyPrivacyItem(draftPrivacyLayer, draft, sourceFull, clip);
        draftLastDirtyRoi = newRoi;
        return draftPrivacyLayer;
    }

    void EnsureDraftBrushMask(int w, int h)
    {
        if (draftBrushMask == null || draftMaskW != w || draftMaskH != h)
        {
            draftBrushMask = new byte[w * h];
            draftMaskW = w;
            draftMaskH = h;
        }
    }

    // ===================== PRIVACY PIXEL FILTERS (UNSAFE FAST PATHS) =====================

    void ApplyPrivacyItem(Bitmap bmp, SnipAnnotationItem item, Bitmap sourceFull, Rectangle clip)
    {
        if (item.Kind == SnipAnnotationKind.BrushMosaic)
        {
            ApplyBrushMosaicItem(bmp, item, sourceFull, clip);
            return;
        }

        Rectangle roi = GetClampedPrivacyRoi(item, bmp.Width, bmp.Height);
        if (roi.Width <= 1 || roi.Height <= 1) return;

        if (item.Kind == SnipAnnotationKind.RectBlackout)
        {
            ApplyBlackoutFast(bmp, roi);
            return;
        }
        if (item.Kind == SnipAnnotationKind.RectMosaic)
        {
            int blockSize = GetMosaicBlockSize(item);
            ApplyGridAlignedMosaic(bmp, roi, blockSize);
            return;
        }
        if (item.Kind == SnipAnnotationKind.RectBlur)
        {
            int radius = GetBlurRadius(item);
            ApplySeparableBoxGaussianBlur(bmp, roi, radius);
        }
    }

    void ApplyBrushMosaicItem(Bitmap bmp, SnipAnnotationItem item, Bitmap sourceFull, Rectangle clip)
    {
        if (item.Points == null || item.Points.Count == 0) return;
        RectangleF bf = GetItemBounds(item);
        Rectangle roi = ClampRect(bf, bmp.Width, bmp.Height);
        if (roi.Width <= 0 || roi.Height <= 0) return;

        int blockSize = GetMosaicBlockSize(item);
        EnsureMosaicBlockBuffer(bmp, sourceFull, clip, blockSize);

        // Allocate tight 1-channel mask covering ONLY this stroke's ROI (tiny memory footprint!)
        int mw = roi.Width;
        int mh = roi.Height;
        byte[] mask = new byte[mw * mh];
        float rad = Math.Max(6f, item.BrushRadius);

        if (item.Points.Count == 1)
        {
            PointF p0 = new PointF(item.Points[0].X - roi.X, item.Points[0].Y - roi.Y);
            StampCapsuleToMask(mask, mw, mh, p0, p0, rad);
        }
        else
        {
            for (int i = 1; i < item.Points.Count; i++)
            {
                PointF a = new PointF(item.Points[i - 1].X - roi.X, item.Points[i - 1].Y - roi.Y);
                PointF b = new PointF(item.Points[i].X - roi.X, item.Points[i].Y - roi.Y);
                StampCapsuleToMask(mask, mw, mh, a, b, rad);
            }
        }

        CompositeLocalMaskMosaic(bmp, roi, mask, cachedMosaicBlocks, cachedMosaicCols, blockSize);
    }

    void EnsureMosaicBlockBuffer(Bitmap sourceBmp, Bitmap sourceRef, Rectangle clip, int blockSize)
    {
        int w = sourceBmp.Width;
        int h = sourceBmp.Height;
        int cols = (w + blockSize - 1) / blockSize;
        int rows = (h + blockSize - 1) / blockSize;

        if (cachedMosaicBlocks != null
            && cachedMosaicSourceRef == sourceRef
            && cachedMosaicClip == clip
            && cachedMosaicBlockSize == blockSize
            && cachedMosaicCols == cols
            && cachedMosaicRows == rows
            && cachedMosaicVersion == privacyVersion)
        {
            return;
        }

        if (cachedMosaicBlocks == null || cachedMosaicBlocks.Length < cols * rows)
            cachedMosaicBlocks = new uint[cols * rows];

        ComputeMosaicBlockGrid(sourceBmp, blockSize, cols, rows, cachedMosaicBlocks);
        cachedMosaicCols = cols;
        cachedMosaicRows = rows;
        cachedMosaicBlockSize = blockSize;
        cachedMosaicSourceRef = sourceRef;
        cachedMosaicClip = clip;
        cachedMosaicVersion = privacyVersion;
    }

    static PixelFormat Lock32Fmt(Bitmap bmp)
    {
        return bmp.PixelFormat == PixelFormat.Format32bppPArgb
            ? PixelFormat.Format32bppPArgb
            : PixelFormat.Format32bppArgb;
    }

    static unsafe void ComputeMosaicBlockGrid(Bitmap bmp, int blockSize, int cols, int rows, uint[] blocks)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, Lock32Fmt(bmp));
        try
        {
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;
            for (int gy = 0; gy < rows; gy++)
            {
                int y0 = gy * blockSize;
                int y1 = Math.Min(h, y0 + blockSize);
                int rowBase = gy * cols;
                for (int gx = 0; gx < cols; gx++)
                {
                    int x0 = gx * blockSize;
                    int x1 = Math.Min(w, x0 + blockSize);
                    int sb = 0, sg = 0, sr = 0, cnt = 0;
                    for (int y = y0; y < y1; y++)
                    {
                        byte* row = scan0 + y * stride + x0 * 4;
                        for (int x = x0; x < x1; x++)
                        {
                            sb += row[0];
                            sg += row[1];
                            sr += row[2];
                            row += 4;
                            cnt++;
                        }
                    }
                    if (cnt == 0)
                    {
                        blocks[rowBase + gx] = 0xFF000000u;
                    }
                    else
                    {
                        uint b = (uint)(sb / cnt);
                        uint g = (uint)(sg / cnt);
                        uint r = (uint)(sr / cnt);
                        blocks[rowBase + gx] = 0xFF000000u | (r << 16) | (g << 8) | b;
                    }
                }
            }
        }
        finally { bmp.UnlockBits(bd); }
    }

    static Rectangle StampCapsuleToMask(byte[] mask, int mw, int mh, PointF a, PointF b, float radius)
    {
        float r2 = radius * radius;
        int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.X, b.X) - radius));
        int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, b.Y) - radius));
        int x1 = Math.Min(mw - 1, (int)Math.Ceiling(Math.Max(a.X, b.X) + radius));
        int y1 = Math.Min(mh - 1, (int)Math.Ceiling(Math.Max(a.Y, b.Y) + radius));
        if (x1 < x0 || y1 < y0) return Rectangle.Empty;

        float abx = b.X - a.X;
        float aby = b.Y - a.Y;
        float abLen2 = abx * abx + aby * aby;

        for (int y = y0; y <= y1; y++)
        {
            int rowOff = y * mw;
            float py = y + 0.5f;
            for (int x = x0; x <= x1; x++)
            {
                if (mask[rowOff + x] != 0) continue;
                float px = x + 0.5f;
                float dx, dy;
                if (abLen2 < 0.0001f)
                {
                    dx = px - a.X;
                    dy = py - a.Y;
                }
                else
                {
                    float t = ((px - a.X) * abx + (py - a.Y) * aby) / abLen2;
                    if (t < 0f) t = 0f;
                    else if (t > 1f) t = 1f;
                    dx = px - (a.X + t * abx);
                    dy = py - (a.Y + t * aby);
                }
                if (dx * dx + dy * dy <= r2)
                    mask[rowOff + x] = 255;
            }
        }
        return Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1);
    }

    static unsafe void CompositeMaskedMosaicRect(Bitmap dst, byte[] fullMask, int maskStride, Rectangle dirty, uint[] blocks, int blockCols, int blockSize)
    {
        Rectangle r = Rectangle.Intersect(dirty, new Rectangle(0, 0, dst.Width, dst.Height));
        if (r.Width <= 0 || r.Height <= 0) return;

        BitmapData bd = dst.LockBits(r, ImageLockMode.ReadWrite, Lock32Fmt(dst));
        try
        {
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;
            for (int ly = 0; ly < r.Height; ly++)
            {
                int gy = r.Y + ly;
                int blockRow = (gy / blockSize) * blockCols;
                int maskRow = gy * maskStride + r.X;
                uint* dstRow = (uint*)(scan0 + ly * stride);
                for (int lx = 0; lx < r.Width; lx++)
                {
                    if (fullMask[maskRow + lx] != 0)
                    {
                        int gx = r.X + lx;
                        dstRow[lx] = blocks[blockRow + (gx / blockSize)];
                    }
                }
            }
        }
        finally { dst.UnlockBits(bd); }
    }

    static unsafe void CompositeLocalMaskMosaic(Bitmap dst, Rectangle roi, byte[] localMask, uint[] blocks, int blockCols, int blockSize)
    {
        BitmapData bd = dst.LockBits(roi, ImageLockMode.ReadWrite, Lock32Fmt(dst));
        try
        {
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;
            int rw = roi.Width;
            int rh = roi.Height;
            for (int ly = 0; ly < rh; ly++)
            {
                int gy = roi.Y + ly;
                int blockRow = (gy / blockSize) * blockCols;
                int maskRow = ly * rw;
                uint* dstRow = (uint*)(scan0 + ly * stride);
                for (int lx = 0; lx < rw; lx++)
                {
                    if (localMask[maskRow + lx] != 0)
                    {
                        int gx = roi.X + lx;
                        dstRow[lx] = blocks[blockRow + (gx / blockSize)];
                    }
                }
            }
        }
        finally { dst.UnlockBits(bd); }
    }

    static unsafe void ApplyBlackoutFast(Bitmap bmp, Rectangle roi)
    {
        BitmapData bd = bmp.LockBits(roi, ImageLockMode.WriteOnly, Lock32Fmt(bmp));
        try
        {
            const uint fill = 0xFF16181Eu; // Color.FromArgb(255, 22, 24, 30)
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;
            int rw = roi.Width;
            int rh = roi.Height;
            for (int y = 0; y < rh; y++)
            {
                uint* row = (uint*)(scan0 + y * stride);
                for (int x = 0; x < rw; x++) row[x] = fill;
            }
        }
        finally { bmp.UnlockBits(bd); }
    }

    static unsafe void ApplyGridAlignedMosaic(Bitmap bmp, Rectangle roi, int blockSize)
    {
        BitmapData bd = bmp.LockBits(roi, ImageLockMode.ReadWrite, Lock32Fmt(bmp));
        try
        {
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;
            int rw = roi.Width;
            int rh = roi.Height;
            int firstGy = roi.Y / blockSize;
            int lastGy = (roi.Bottom - 1) / blockSize;
            int firstGx = roi.X / blockSize;
            int lastGx = (roi.Right - 1) / blockSize;

            for (int gy = firstGy; gy <= lastGy; gy++)
            {
                int y0 = Math.Max(0, gy * blockSize - roi.Y);
                int y1 = Math.Min(rh, (gy + 1) * blockSize - roi.Y);
                for (int gx = firstGx; gx <= lastGx; gx++)
                {
                    int x0 = Math.Max(0, gx * blockSize - roi.X);
                    int x1 = Math.Min(rw, (gx + 1) * blockSize - roi.X);
                    int sb = 0, sg = 0, sr = 0, cnt = 0;
                    for (int y = y0; y < y1; y++)
                    {
                        byte* p = scan0 + y * stride + x0 * 4;
                        for (int x = x0; x < x1; x++)
                        {
                            sb += p[0]; sg += p[1]; sr += p[2];
                            p += 4;
                            cnt++;
                        }
                    }
                    if (cnt == 0) continue;
                    uint col = 0xFF000000u | ((uint)(sr / cnt) << 16) | ((uint)(sg / cnt) << 8) | (uint)(sb / cnt);
                    for (int y = y0; y < y1; y++)
                    {
                        uint* row = (uint*)(scan0 + y * stride);
                        for (int x = x0; x < x1; x++) row[x] = col;
                    }
                }
            }
        }
        finally { bmp.UnlockBits(bd); }
    }

    // Two-pass separable O(N) box Gaussian blur with clamped edges (zero Marshal.Copy overhead!)
    unsafe void ApplySeparableBoxGaussianBlur(Bitmap bmp, Rectangle roi, int radius)
    {
        int w = roi.Width;
        int h = roi.Height;
        if (w <= 1 || h <= 1) return;
        radius = Math.Max(2, Math.Min(28, radius));
        int needed = w * h * 4;
        if (blurBufA == null || blurBufA.Length < needed) blurBufA = new byte[needed];
        if (blurBufB == null || blurBufB.Length < needed) blurBufB = new byte[needed];

        int kernel = radius * 2 + 1;
        BitmapData bd = bmp.LockBits(roi, ImageLockMode.ReadWrite, Lock32Fmt(bmp));
        try
        {
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;

            fixed (byte* srcBase = blurBufA)
            fixed (byte* tmpBase = blurBufB)
            {
                // Copy ROI into tightly packed buffer A
                for (int y = 0; y < h; y++)
                {
                    uint* s = (uint*)(scan0 + y * stride);
                    uint* d = (uint*)(srcBase + y * w * 4);
                    for (int x = 0; x < w; x++) d[x] = s[x];
                }

                // 2 separable passes (H + V each) -> smooth O(N) box Gaussian approximation
                for (int pass = 0; pass < 2; pass++)
                {
                    // Horizontal pass: A -> B
                    for (int y = 0; y < h; y++)
                    {
                        byte* rowIn = srcBase + y * w * 4;
                        byte* rowOut = tmpBase + y * w * 4;

                        int sb = rowIn[0] * (radius + 1);
                        int sg = rowIn[1] * (radius + 1);
                        int sr = rowIn[2] * (radius + 1);
                        for (int k = 1; k <= radius; k++)
                        {
                            int cx = k < w ? k : (w - 1);
                            byte* p = rowIn + cx * 4;
                            sb += p[0]; sg += p[1]; sr += p[2];
                        }

                        for (int x = 0; x < w; x++)
                        {
                            byte* dp = rowOut + x * 4;
                            dp[0] = (byte)(sb / kernel);
                            dp[1] = (byte)(sg / kernel);
                            dp[2] = (byte)(sr / kernel);
                            dp[3] = 255;

                            int addX = x + radius + 1;
                            if (addX >= w) addX = w - 1;
                            int remX = x - radius;
                            if (remX < 0) remX = 0;
                            byte* pa = rowIn + addX * 4;
                            byte* pr = rowIn + remX * 4;
                            sb += pa[0] - pr[0];
                            sg += pa[1] - pr[1];
                            sr += pa[2] - pr[2];
                        }
                    }

                    // Vertical pass: B -> A
                    int rowBytes = w * 4;
                    for (int x = 0; x < w; x++)
                    {
                        int xOff = x * 4;
                        byte* col0 = tmpBase + xOff;
                        int sb = col0[0] * (radius + 1);
                        int sg = col0[1] * (radius + 1);
                        int sr = col0[2] * (radius + 1);
                        for (int k = 1; k <= radius; k++)
                        {
                            int cy = k < h ? k : (h - 1);
                            byte* p = tmpBase + cy * rowBytes + xOff;
                            sb += p[0]; sg += p[1]; sr += p[2];
                        }

                        for (int y = 0; y < h; y++)
                        {
                            byte* dp = srcBase + y * rowBytes + xOff;
                            dp[0] = (byte)(sb / kernel);
                            dp[1] = (byte)(sg / kernel);
                            dp[2] = (byte)(sr / kernel);
                            dp[3] = 255;

                            int addY = y + radius + 1;
                            if (addY >= h) addY = h - 1;
                            int remY = y - radius;
                            if (remY < 0) remY = 0;
                            byte* pa = tmpBase + addY * rowBytes + xOff;
                            byte* pr = tmpBase + remY * rowBytes + xOff;
                            sb += pa[0] - pr[0];
                            sg += pa[1] - pr[1];
                            sr += pa[2] - pr[2];
                        }
                    }
                }

                // Copy blurred A back to bitmap ROI
                for (int y = 0; y < h; y++)
                {
                    uint* s = (uint*)(srcBase + y * w * 4);
                    uint* d = (uint*)(scan0 + y * stride);
                    for (int x = 0; x < w; x++) d[x] = s[x];
                }
            }
        }
        finally { bmp.UnlockBits(bd); }
    }

    static unsafe void CopyBitmapRegionFast(Bitmap src, Rectangle srcRect, Bitmap dst, Point dstOrigin)
    {
        Rectangle sr = Rectangle.Intersect(srcRect, new Rectangle(0, 0, src.Width, src.Height));
        if (sr.Width <= 0 || sr.Height <= 0) return;
        int w = Math.Min(sr.Width, dst.Width - dstOrigin.X);
        int h = Math.Min(sr.Height, dst.Height - dstOrigin.Y);
        if (w <= 0 || h <= 0) return;

        BitmapData bdSrc = src.LockBits(new Rectangle(sr.X, sr.Y, w, h), ImageLockMode.ReadOnly, Lock32Fmt(src));
        BitmapData bdDst = dst.LockBits(new Rectangle(dstOrigin.X, dstOrigin.Y, w, h), ImageLockMode.WriteOnly, Lock32Fmt(dst));
        try
        {
            byte* pSrc = (byte*)bdSrc.Scan0;
            byte* pDst = (byte*)bdDst.Scan0;
            int sStride = bdSrc.Stride;
            int dStride = bdDst.Stride;
            int rowUints = w;
            for (int y = 0; y < h; y++)
            {
                uint* s = (uint*)(pSrc + y * sStride);
                uint* d = (uint*)(pDst + y * dStride);
                for (int x = 0; x < rowUints; x++) d[x] = s[x] | 0xFF000000u;
            }
        }
        finally
        {
            src.UnlockBits(bdSrc);
            dst.UnlockBits(bdDst);
        }
    }

    // ===================== VECTOR RENDERING (ALL 15 KINDS) =====================

    static void DrawVectorItem(Graphics g, SnipAnnotationItem it, bool selected, float uiDpi)
    {
        float w = Math.Max(1.5f, it.StrokeWidth);

        switch (it.Kind)
        {
            case SnipAnnotationKind.Rect:
            {
                RectangleF r = MakeNormalizedRect(it.Start, it.End);
                if (r.Width >= 1f || r.Height >= 1f)
                {
                    using (var pen = new Pen(it.Color, w) { LineJoin = LineJoin.Round })
                        g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                }
                break;
            }
            case SnipAnnotationKind.RoundRect:
            {
                RectangleF r = MakeNormalizedRect(it.Start, it.End);
                if (r.Width >= 1f && r.Height >= 1f)
                {
                    float rad = GetRoundRectRadius(r);
                    using (var pen = new Pen(it.Color, w) { LineJoin = LineJoin.Round })
                    using (var gp = MakeRoundPath(r, rad))
                        g.DrawPath(pen, gp);
                }
                break;
            }
            case SnipAnnotationKind.Ellipse:
            {
                RectangleF r = MakeNormalizedRect(it.Start, it.End);
                if (r.Width >= 1f && r.Height >= 1f)
                {
                    using (var pen = new Pen(it.Color, w))
                        g.DrawEllipse(pen, r);
                }
                break;
            }
            case SnipAnnotationKind.Line:
            {
                if (Dist(it.Start, it.End) >= 1f)
                {
                    using (var pen = new Pen(it.Color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(pen, it.Start, it.End);
                }
                break;
            }
            case SnipAnnotationKind.Arrow:
            {
                DrawArrowVector(g, it.Start, it.End, it.Color, w);
                break;
            }
            case SnipAnnotationKind.CurvedArrow:
            {
                DrawCurvedArrowVector(g, it, w);
                break;
            }
            case SnipAnnotationKind.Freehand:
            case SnipAnnotationKind.Highlighter:
            {
                DrawFreehandVector(g, it, w);
                break;
            }
            case SnipAnnotationKind.StepNumber:
            {
                DrawStepNumberVector(g, it);
                break;
            }
            case SnipAnnotationKind.TextOutlined:
            case SnipAnnotationKind.TextCard:
            {
                DrawTextVector(g, it);
                break;
            }
        }

        if (selected)
            DrawSelectedItemHandles(g, it, uiDpi);
    }

    static void DrawArrowVector(Graphics g, PointF start, PointF end, Color col, float w)
    {
        float dx = end.X - start.X;
        float dy = end.Y - start.Y;
        float len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < 3f) return;

        float headLen = Math.Max(13f, w * 3.8f);
        float headW = headLen * 0.52f;
        float ux = dx / len;
        float uy = dy / len;

        PointF shaftEnd = new PointF(end.X - ux * headLen * 0.68f, end.Y - uy * headLen * 0.68f);
        using (var pen = new Pen(col, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(pen, start, shaftEnd);

        DrawArrowHeadDart(g, end, ux, uy, headLen, headW, col);
    }

    static void DrawCurvedArrowVector(Graphics g, SnipAnnotationItem it, float w)
    {
        float chord = Dist(it.Start, it.End);
        if (chord < 3f) return;

        PointF q = GetCurvedArrowControlPoint(it);
        float headLen = Math.Max(13f, w * 3.8f);
        float headW = headLen * 0.52f;

        float tdx = it.End.X - q.X;
        float tdy = it.End.Y - q.Y;
        float tlen = (float)Math.Sqrt(tdx * tdx + tdy * tdy);
        if (tlen < 0.5f)
        {
            tdx = it.End.X - it.Start.X;
            tdy = it.End.Y - it.Start.Y;
            tlen = Math.Max(1f, (float)Math.Sqrt(tdx * tdx + tdy * tdy));
        }
        float ux = tdx / tlen;
        float uy = tdy / tlen;

        PointF tipBack = new PointF(it.End.X - ux * headLen * 0.62f, it.End.Y - uy * headLen * 0.62f);
        // Exact quadratic-to-cubic Bezier conversion: C1 = P0 + 2/3*(Q - P0), C2 = P2 + 2/3*(Q - P2)
        PointF c1 = new PointF(it.Start.X + (q.X - it.Start.X) * (2f / 3f), it.Start.Y + (q.Y - it.Start.Y) * (2f / 3f));
        PointF c2 = new PointF(tipBack.X + (q.X - tipBack.X) * (2f / 3f), tipBack.Y + (q.Y - tipBack.Y) * (2f / 3f));

        using (var pen = new Pen(it.Color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawBezier(pen, it.Start, c1, c2, tipBack);

        DrawArrowHeadDart(g, it.End, ux, uy, headLen, headW, it.Color);
    }

    static void DrawArrowHeadDart(Graphics g, PointF tip, float ux, float uy, float headLen, float headW, Color col)
    {
        PointF left = new PointF(tip.X - ux * headLen - uy * headW, tip.Y - uy * headLen + ux * headW);
        PointF notch = new PointF(tip.X - ux * headLen * 0.78f, tip.Y - uy * headLen * 0.78f);
        PointF right = new PointF(tip.X - ux * headLen + uy * headW, tip.Y - uy * headLen - ux * headW);
        PointF[] poly = { tip, left, notch, right };
        using (var br = new SolidBrush(col))
            g.FillPolygon(br, poly);
    }

    static void DrawFreehandVector(Graphics g, SnipAnnotationItem it, float w)
    {
        if (it.Points == null || it.Points.Count == 0) return;
        bool isHi = it.Kind == SnipAnnotationKind.Highlighter;
        Color col = isHi ? Color.FromArgb(108, it.Color.R, it.Color.G, it.Color.B) : it.Color;
        float pw = isHi ? Math.Max(14f, w * 4.5f) : w;

        if (it.Points.Count == 1)
        {
            using (var br = new SolidBrush(col))
                g.FillEllipse(br, it.Points[0].X - pw * 0.5f, it.Points[0].Y - pw * 0.5f, pw, pw);
            return;
        }

        PointF[] smoothed = SmoothPolylineChaikin(it.Points, it.Points.Count >= 3 ? 2 : 0);
        using (var pen = new Pen(col, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(pen, smoothed);
    }

    static PointF[] SmoothPolylineChaikin(List<PointF> pts, int iterations)
    {
        int n = pts.Count;
        if (iterations <= 0 || n < 3) return pts.ToArray();

        List<PointF> cur = pts;
        for (int it = 0; it < iterations; it++)
        {
            int c = cur.Count;
            if (c < 3 || c > 2400) break;
            var next = new List<PointF>(c * 2);
            next.Add(cur[0]);
            for (int i = 0; i < c - 1; i++)
            {
                PointF p0 = cur[i];
                PointF p1 = cur[i + 1];
                if (i > 0)
                    next.Add(new PointF(0.75f * p0.X + 0.25f * p1.X, 0.75f * p0.Y + 0.25f * p1.Y));
                if (i < c - 2)
                    next.Add(new PointF(0.25f * p0.X + 0.75f * p1.X, 0.25f * p0.Y + 0.75f * p1.Y));
            }
            next.Add(cur[c - 1]);
            cur = next;
        }
        return cur.ToArray();
    }

    static void DrawStepNumberVector(Graphics g, SnipAnnotationItem it)
    {
        float rad = GetStepBadgeRadius(it);
        float dx = it.End.X - it.Start.X;
        float dy = it.End.Y - it.Start.Y;
        float len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len > rad + 8f)
        {
            float ux = dx / len;
            float uy = dy / len;
            PointF tail = new PointF(it.Start.X + ux * (rad - 1f), it.Start.Y + uy * (rad - 1f));
            DrawArrowVector(g, tail, it.End, it.Color, Math.Max(2.2f, rad * 0.19f));
        }

        var cr = new RectangleF(it.Start.X - rad, it.Start.Y - rad, rad * 2f, rad * 2f);
        // Subtle drop shadow for depth on light screenshots
        using (var sh = new SolidBrush(Color.FromArgb(44, 0, 0, 0)))
            g.FillEllipse(sh, cr.X, cr.Y + 1.5f, cr.Width, cr.Height);

        using (var br = new SolidBrush(it.Color))
            g.FillEllipse(br, cr);

        bool lightBadge = SnipThemePalette.RelativeLuminance(it.Color) > 0.62;
        Color ringCol = lightBadge ? Color.FromArgb(220, 42, 46, 58) : Color.White;
        Color numCol = lightBadge ? Color.FromArgb(255, 28, 30, 38) : Color.White;

        using (var wp = new Pen(ringCol, 2.0f))
            g.DrawEllipse(wp, cr);

        string label = Math.Max(1, it.StepNum).ToString(CultureInfo.InvariantCulture);
        float fontPx = label.Length >= 2 ? rad * 0.92f : rad * 1.12f;
        using (var f = new Font("Segoe UI", fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var nb = new SolidBrush(numCol))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            var textR = new RectangleF(cr.X, cr.Y + 0.5f, cr.Width, cr.Height);
            g.DrawString(label, f, nb, textR, sf);
        }
    }

    static void DrawTextVector(Graphics g, SnipAnnotationItem it)
    {
        if (string.IsNullOrEmpty(it.Text)) return;
        float fpx = Math.Max(12f, it.FontSize > 1f ? it.FontSize : 22f);
        string fam = string.IsNullOrEmpty(it.FontFamily) ? "Segoe UI" : it.FontFamily;

        using (var f = CreateTextFont(fam, fpx))
        using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone())
        {
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            SizeF sz = g.MeasureString(it.Text, f, PointF.Empty, sf);

            if (it.Kind == SnipAnnotationKind.TextCard)
            {
                float padX = 10f;
                float padY = 6f;
                var pill = new RectangleF(it.Start.X, it.Start.Y, Math.Max(24f, sz.Width + padX * 2f), Math.Max(fpx * 1.25f, sz.Height + padY * 2f));
                bool lightFg = SnipThemePalette.RelativeLuminance(it.Color) > 0.55;
                Color bgCol = lightFg ? Color.FromArgb(208, 22, 24, 32) : Color.FromArgb(228, 255, 255, 255);
                Color brdCol = lightFg ? Color.FromArgb(135, 255, 255, 255) : Color.FromArgb(150, it.Color.R, it.Color.G, it.Color.B);

                using (var gp = MakeRoundPath(pill, 6f))
                using (var bg = new SolidBrush(bgCol))
                using (var border = new Pen(brdCol, 1.5f))
                {
                    g.FillPath(bg, gp);
                    g.DrawPath(border, gp);
                }
                using (var tb = new SolidBrush(it.Color))
                    g.DrawString(it.Text, f, tb, pill.X + padX, pill.Y + padY, sf);
            }
            else
            {
                // WeChat-style clean halo/outlined text using DrawString so Vietnamese + CJK font fallback NEVER produces tofu!
                float x = it.Start.X + 4f;
                float y = it.Start.Y + 3f;
                bool lightFg = SnipThemePalette.RelativeLuminance(it.Color) > 0.48;
                Color halo = lightFg ? Color.FromArgb(216, 18, 20, 28) : Color.FromArgb(236, 255, 255, 255);
                float rOuter = Math.Max(1.3f, fpx * 0.085f);
                float rDiag = rOuter * 0.72f;

                using (var hb = new SolidBrush(halo))
                {
                    g.DrawString(it.Text, f, hb, x - rOuter, y, sf);
                    g.DrawString(it.Text, f, hb, x + rOuter, y, sf);
                    g.DrawString(it.Text, f, hb, x, y - rOuter, sf);
                    g.DrawString(it.Text, f, hb, x, y + rOuter, sf);
                    g.DrawString(it.Text, f, hb, x - rDiag, y - rDiag, sf);
                    g.DrawString(it.Text, f, hb, x + rDiag, y - rDiag, sf);
                    g.DrawString(it.Text, f, hb, x - rDiag, y + rDiag, sf);
                    g.DrawString(it.Text, f, hb, x + rDiag, y + rDiag, sf);
                }
                using (var tb = new SolidBrush(it.Color))
                    g.DrawString(it.Text, f, tb, x, y, sf);
            }
        }
    }

    static void DrawPrivacyDraftOutline(Graphics g, SnipAnnotationItem draft, float uiDpi)
    {
        RectangleF r = MakeNormalizedRect(draft.Start, draft.End);
        if (r.Width < 2f || r.Height < 2f) return;
        using (var pen = new Pen(Color.FromArgb(210, 234, 126, 54), 1.25f * uiDpi) { DashStyle = DashStyle.Dash })
            g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
    }

    static void DrawSelectedItemHandles(Graphics g, SnipAnnotationItem it, float uiDpi)
    {
        float hr = 4.2f * uiDpi;
        Color accent = Color.FromArgb(234, 126, 54);
        Color blue = Color.FromArgb(48, 136, 240);

        if (it.Kind == SnipAnnotationKind.Line || it.Kind == SnipAnnotationKind.Arrow)
        {
            DrawEndpointHandle(g, it.Start, hr, Color.White, blue, uiDpi);
            DrawEndpointHandle(g, it.End, hr, Color.White, blue, uiDpi);
            return;
        }
        if (it.Kind == SnipAnnotationKind.CurvedArrow)
        {
            PointF mid = GetCurvedArrowMidpoint(it);
            DrawEndpointHandle(g, it.Start, hr, Color.White, blue, uiDpi);
            DrawEndpointHandle(g, it.End, hr, Color.White, blue, uiDpi);
            // Distinct center bend handle so user immediately sees the curve is bendable
            DrawEndpointHandle(g, mid, hr * 1.08f, accent, Color.White, uiDpi);
            return;
        }
        if (it.Kind == SnipAnnotationKind.StepNumber)
        {
            RectangleF b = GetItemBounds(it);
            b.Inflate(3f * uiDpi, 3f * uiDpi);
            using (var sp = new Pen(Color.FromArgb(190, blue), 1.2f * uiDpi) { DashStyle = DashStyle.Dash })
                g.DrawRectangle(sp, b.X, b.Y, b.Width, b.Height);
            if (Dist(it.Start, it.End) > 6f)
                DrawEndpointHandle(g, it.End, hr, Color.White, blue, uiDpi);
            return;
        }
        if (IsRectBackedKind(it.Kind))
        {
            RectangleF r = MakeNormalizedRect(it.Start, it.End);
            using (var sp = new Pen(Color.FromArgb(185, blue), 1.2f * uiDpi) { DashStyle = DashStyle.Dash })
                g.DrawRectangle(sp, r.X, r.Y, r.Width, r.Height);
            PointF[] pts = GetRectHandleCenters(r);
            for (int i = 0; i < pts.Length; i++)
                DrawEndpointHandle(g, pts[i], hr * 0.92f, Color.White, blue, uiDpi);
            return;
        }

        // Freehand / Highlighter / BrushMosaic / Text: crisp dashed bounding outline
        RectangleF bounds = GetItemBounds(it);
        if (!bounds.IsEmpty)
        {
            bounds.Inflate(3f * uiDpi, 3f * uiDpi);
            using (var sp = new Pen(Color.FromArgb(200, blue), 1.25f * uiDpi) { DashStyle = DashStyle.Dash })
                g.DrawRectangle(sp, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }
    }

    static void DrawEndpointHandle(Graphics g, PointF center, float radius, Color fill, Color border, float uiDpi)
    {
        var r = new RectangleF(center.X - radius, center.Y - radius, radius * 2f, radius * 2f);
        using (var sh = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
            g.FillEllipse(sh, r.X, r.Y + 1f * uiDpi, r.Width, r.Height);
        using (var br = new SolidBrush(fill))
            g.FillEllipse(br, r);
        using (var pen = new Pen(border, 1.6f * uiDpi))
            g.DrawEllipse(pen, r);
    }

    // ===================== HELPERS =====================

    static Font CreateTextFont(string family, float pixelSize)
    {
        try { return new Font(family, pixelSize, FontStyle.Bold, GraphicsUnit.Pixel); }
        catch (Exception) { return new Font("Segoe UI", pixelSize, FontStyle.Bold, GraphicsUnit.Pixel); }
    }

    static int GetMosaicBlockSize(SnipAnnotationItem item)
    {
        if (item.BrushRadius >= 24f) return 18;
        if (item.BrushRadius >= 15f) return 13;
        if (item.BrushRadius > 1f) return 9;
        return Math.Max(8, (int)Math.Round(item.StrokeWidth * 3.2f));
    }

    static int GetBlurRadius(SnipAnnotationItem item)
    {
        if (item.BrushRadius >= 24f) return 16;
        if (item.BrushRadius >= 15f) return 10;
        if (item.BrushRadius > 1f) return 6;
        return Math.Max(5, (int)Math.Round(item.StrokeWidth * 2.5f));
    }

    static float GetStepBadgeRadius(SnipAnnotationItem item)
    {
        if (item.StrokeWidth >= 6f) return 18f;
        if (item.StrokeWidth <= 2.5f) return 11.5f;
        return 14.5f;
    }

    static bool IsRectBackedKind(SnipAnnotationKind k)
    {
        return k == SnipAnnotationKind.Rect
            || k == SnipAnnotationKind.RoundRect
            || k == SnipAnnotationKind.Ellipse
            || k == SnipAnnotationKind.RectMosaic
            || k == SnipAnnotationKind.RectBlur
            || k == SnipAnnotationKind.RectBlackout;
    }

    static RectangleF MakeNormalizedRect(PointF a, PointF b)
    {
        float x0 = Math.Min(a.X, b.X);
        float y0 = Math.Min(a.Y, b.Y);
        float x1 = Math.Max(a.X, b.X);
        float y1 = Math.Max(a.Y, b.Y);
        return RectangleF.FromLTRB(x0, y0, x1, y1);
    }

    static Rectangle GetClampedPrivacyRoi(SnipAnnotationItem item, int bmpW, int bmpH)
    {
        RectangleF rf = MakeNormalizedRect(item.Start, item.End);
        return ClampRect(rf, bmpW, bmpH);
    }

    static Rectangle ClampRect(RectangleF rf, int bmpW, int bmpH)
    {
        int x0 = Math.Max(0, (int)Math.Floor(rf.Left));
        int y0 = Math.Max(0, (int)Math.Floor(rf.Top));
        int x1 = Math.Min(bmpW, (int)Math.Ceiling(rf.Right));
        int y1 = Math.Min(bmpH, (int)Math.Ceiling(rf.Bottom));
        if (x1 <= x0 || y1 <= y0) return Rectangle.Empty;
        return Rectangle.FromLTRB(x0, y0, x1, y1);
    }

    static PointF[] GetRectHandleCenters(RectangleF r)
    {
        float mx = r.Left + r.Width * 0.5f;
        float my = r.Top + r.Height * 0.5f;
        return new[]
        {
            new PointF(r.Left, r.Top), new PointF(mx, r.Top), new PointF(r.Right, r.Top),
            new PointF(r.Right, my), new PointF(r.Right, r.Bottom), new PointF(mx, r.Bottom),
            new PointF(r.Left, r.Bottom), new PointF(r.Left, my)
        };
    }

    static float GetRoundRectRadius(RectangleF r)
    {
        return Math.Min(14f, Math.Min(r.Width, r.Height) * 0.28f);
    }

    static GraphicsPath MakeRoundPath(RectangleF r, float rad)
    {
        float d = Math.Max(2f, Math.Min(rad * 2f, Math.Min(r.Width, r.Height)));
        var gp = new GraphicsPath();
        gp.AddArc(r.X, r.Y, d, d, 180, 90);
        gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }

    static bool InflatedContains(RectangleF r, PointF pt, float pad)
    {
        return pt.X >= r.Left - pad && pt.X <= r.Right + pad && pt.Y >= r.Top - pad && pt.Y <= r.Bottom + pad;
    }

    static float Dist(PointF a, PointF b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    static float DistSq(PointF a, PointF b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y;
        return dx * dx + dy * dy;
    }

    static float DistPointToSegment(PointF p, PointF a, PointF b)
    {
        float abx = b.X - a.X;
        float aby = b.Y - a.Y;
        float len2 = abx * abx + aby * aby;
        if (len2 < 0.0001f) return Dist(p, a);
        float t = ((p.X - a.X) * abx + (p.Y - a.Y) * aby) / len2;
        if (t < 0f) t = 0f;
        else if (t > 1f) t = 1f;
        float cx = a.X + t * abx;
        float cy = a.Y + t * aby;
        float dx = p.X - cx, dy = p.Y - cy;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    static float DistToPolyline(PointF pt, List<PointF> pts)
    {
        if (pts.Count == 1) return Dist(pt, pts[0]);
        float best = float.MaxValue;
        for (int i = 1; i < pts.Count; i++)
        {
            float d = DistPointToSegment(pt, pts[i - 1], pts[i]);
            if (d < best) best = d;
        }
        return best;
    }

    static float DistToQuadraticBezier(PointF pt, PointF p0, PointF q, PointF p2, int steps)
    {
        float best = float.MaxValue;
        PointF prev = p0;
        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            float u = 1f - t;
            PointF cur = new PointF(
                u * u * p0.X + 2f * u * t * q.X + t * t * p2.X,
                u * u * p0.Y + 2f * u * t * q.Y + t * t * p2.Y);
            float d = DistPointToSegment(pt, prev, cur);
            if (d < best) best = d;
            prev = cur;
        }
        return best;
    }

    static float DistToEllipsePerimeter(PointF pt, RectangleF r)
    {
        float cx = r.Left + r.Width * 0.5f;
        float cy = r.Top + r.Height * 0.5f;
        float rx = r.Width * 0.5f;
        float ry = r.Height * 0.5f;
        if (rx < 1f || ry < 1f)
            return DistPointToSegment(pt, new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom));

        const int segs = 36;
        float best = float.MaxValue;
        PointF prev = new PointF(cx + rx, cy);
        for (int i = 1; i <= segs; i++)
        {
            double ang = (2.0 * Math.PI * i) / segs;
            PointF cur = new PointF(cx + (float)(Math.Cos(ang) * rx), cy + (float)(Math.Sin(ang) * ry));
            float d = DistPointToSegment(pt, prev, cur);
            if (d < best) best = d;
            prev = cur;
        }
        return best;
    }

    static float DistToRoundRectPerimeter(PointF pt, RectangleF r, float rad)
    {
        float cr = Math.Max(0f, Math.Min(rad, Math.Min(r.Width, r.Height) * 0.5f));
        if (cr < 1f)
        {
            float d1 = DistPointToSegment(pt, new PointF(r.Left, r.Top), new PointF(r.Right, r.Top));
            float d2 = DistPointToSegment(pt, new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom));
            float d3 = DistPointToSegment(pt, new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Bottom));
            float d4 = DistPointToSegment(pt, new PointF(r.Left, r.Bottom), new PointF(r.Left, r.Top));
            return Math.Min(Math.Min(d1, d2), Math.Min(d3, d4));
        }

        float best = float.MaxValue;
        // 4 straight segments
        best = Math.Min(best, DistPointToSegment(pt, new PointF(r.Left + cr, r.Top), new PointF(r.Right - cr, r.Top)));
        best = Math.Min(best, DistPointToSegment(pt, new PointF(r.Right, r.Top + cr), new PointF(r.Right, r.Bottom - cr)));
        best = Math.Min(best, DistPointToSegment(pt, new PointF(r.Right - cr, r.Bottom), new PointF(r.Left + cr, r.Bottom)));
        best = Math.Min(best, DistPointToSegment(pt, new PointF(r.Left, r.Bottom - cr), new PointF(r.Left, r.Top + cr)));

        // 4 corner quarter-arcs
        PointF[] centers =
        {
            new PointF(r.Right - cr, r.Top + cr),
            new PointF(r.Right - cr, r.Bottom - cr),
            new PointF(r.Left + cr, r.Bottom - cr),
            new PointF(r.Left + cr, r.Top + cr)
        };
        double[] startAngles = { -Math.PI * 0.5, 0.0, Math.PI * 0.5, Math.PI };
        for (int c = 0; c < 4; c++)
        {
            PointF prev = new PointF(
                centers[c].X + (float)(Math.Cos(startAngles[c]) * cr),
                centers[c].Y + (float)(Math.Sin(startAngles[c]) * cr));
            for (int s = 1; s <= 5; s++)
            {
                double a = startAngles[c] + (Math.PI * 0.5) * (s / 5.0);
                PointF cur = new PointF(
                    centers[c].X + (float)(Math.Cos(a) * cr),
                    centers[c].Y + (float)(Math.Sin(a) * cr));
                float d = DistPointToSegment(pt, prev, cur);
                if (d < best) best = d;
                prev = cur;
            }
        }
        return best;
    }

    void ReleaseCachedBitmaps()
    {
        if (cachedPrivacyLayer != null) { cachedPrivacyLayer.Dispose(); cachedPrivacyLayer = null; }
        if (draftPrivacyLayer != null) { draftPrivacyLayer.Dispose(); draftPrivacyLayer = null; }
        cachedSourceRef = null;
        cachedMosaicSourceRef = null;
        cachedMosaicBlocks = null;
        draftBrushMask = null;
        blurBufA = null;
        blurBufB = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        ReleaseCachedBitmaps();
    }

    // ===================== SELF-TEST SUITE =====================

    public static double Last4KDragAvgMs { get; private set; }

    public static void RunSelfTest()
    {
        // 1. Test all 15 annotation kinds + BrushMosaic pixel mutation + hollow Rect HitTest + CurvedArrow bend handle
        using (var src = new Bitmap(360, 260, PixelFormat.Format32bppArgb))
        using (var eng = new SnipAnnotationEngineV2())
        {
            using (var g = Graphics.FromImage(src))
            {
                g.Clear(Color.FromArgb(245, 246, 250));
                using (var dark = new SolidBrush(Color.FromArgb(20, 24, 34)))
                {
                    for (int x = 0; x < 360; x += 4)
                        g.FillRectangle(dark, x, 0, 2, 260);
                }
            }

            Rectangle sel = new Rectangle(100, 80, 360, 260);

            // Large hollow Rect from (20,20) to (220,180)
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.Rect, Start = new PointF(20, 20), End = new PointF(220, 180), Color = Color.Red, StrokeWidth = 3f }, sel);
            // Hollow Rect MUST NOT swallow interior click at center (120, 100), MUST capture border click at (20, 100)
            if (eng.HitTest(new PointF(120, 100), 7f) != -1)
                throw new InvalidDataException("Hollow Rect erroneously swallowed center click!");
            if (eng.HitTest(new PointF(22, 100), 7f) != 0)
                throw new InvalidDataException("Hollow Rect failed to capture border click!");

            // Hollow RoundRect & Ellipse interior checks
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.RoundRect, Start = new PointF(240, 20), End = new PointF(340, 110), Color = Color.Orange, StrokeWidth = 3f }, sel);
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.Ellipse, Start = new PointF(240, 130), End = new PointF(340, 230), Color = Color.Blue, StrokeWidth = 3f }, sel);
            if (eng.HitTest(new PointF(290, 65), 7f) != -1)
                throw new InvalidDataException("Hollow RoundRect erroneously swallowed center click!");
            if (eng.HitTest(new PointF(290, 180), 7f) != -1)
                throw new InvalidDataException("Hollow Ellipse erroneously swallowed center click!");
            if (eng.HitTest(new PointF(290, 131), 7f) != 2)
                throw new InvalidDataException("Hollow Ellipse failed to capture border click!");

            // Arrow inside hollow Rect MUST be hittable!
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.Arrow, Start = new PointF(70, 90), End = new PointF(170, 110), Color = Color.Crimson, StrokeWidth = 4f }, sel);
            int hitInner = eng.HitTest(new PointF(120, 100), 7f);
            if (hitInner != 3)
                throw new InvalidDataException("Arrow inside hollow Rect was blocked or missed (got " + hitInner + ")");

            // CurvedArrow with draggable mid-control handle
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.CurvedArrow, Start = new PointF(40, 200), End = new PointF(180, 200), Color = Color.Green, StrokeWidth = 4f }, sel);
            PointF midBefore = GetCurvedArrowMidpoint(eng.GetAt(4));
            if (eng.HitTestItemHandle(4, midBefore, 1f) != SnipItemHandleKind.Control)
                throw new InvalidDataException("CurvedArrow bend control handle not hit");
            eng.ApplyItemHandleDrag(4, SnipItemHandleKind.Control, new PointF(110, 160), false);
            PointF midAfter = GetCurvedArrowMidpoint(eng.GetAt(4));
            if (Math.Abs(midAfter.Y - 160f) > 0.5f)
                throw new InvalidDataException("CurvedArrow bend handle drag did not move curve midpoint accurately");

            // Line, Freehand, Highlighter, StepNumber, TextOutlined, TextCard
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.Line, Start = new PointF(10, 10), End = new PointF(60, 10), Color = Color.Black, StrokeWidth = 2f }, sel);
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.Freehand, Points = new List<PointF> { new PointF(15, 220), new PointF(45, 235), new PointF(80, 222) }, Color = Color.Purple, StrokeWidth = 3f }, sel);
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.Highlighter, Points = new List<PointF> { new PointF(15, 245), new PointF(120, 245) }, Color = Color.Yellow, StrokeWidth = 4f }, sel);
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.StepNumber, Start = new PointF(200, 220), End = new PointF(230, 235), Color = Color.Red, StrokeWidth = 4f }, sel);
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.TextOutlined, Start = new PointF(30, 40), Color = Color.Red, FontSize = 20f, FontFamily = "Segoe UI", Text = "Tiếng Việt ệ ộ ữ ẳ đ" }, sel);
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.TextCard, Start = new PointF(30, 130), Color = Color.Navy, FontSize = 18f, FontFamily = "Microsoft YaHei UI", Text = "你好世界 Card" }, sel);

            // Privacy items: BrushMosaic, RectMosaic, RectBlur, RectBlackout
            eng.Add(new SnipAnnotationItem
            {
                Kind = SnipAnnotationKind.BrushMosaic,
                Points = new List<PointF> { new PointF(60, 70), new PointF(140, 70), new PointF(180, 85) },
                BrushRadius = 14f
            }, sel);
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.RectMosaic, Start = new PointF(250, 30), End = new PointF(310, 70), BrushRadius = 14f }, sel);
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.RectBlur, Start = new PointF(250, 80), End = new PointF(310, 110), BrushRadius = 14f }, sel);
            eng.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.RectBlackout, Start = new PointF(250, 150), End = new PointF(310, 185) }, sel);

            if (eng.Count != 15)
                throw new InvalidDataException("Expected all 15 annotation kinds added, got " + eng.Count);

            using (var outBmp = eng.RenderComposite(src, null, -1, 1f))
            {
                // Verify BrushMosaic altered pixels along the stroke path (high-frequency stripes averaged into mid-gray)
                int brushMutated = 0;
                for (int x = 65; x <= 135; x += 2)
                {
                    Color origC = src.GetPixel(x, 70);
                    Color outC = outBmp.GetPixel(x, 70);
                    if (Math.Abs(origC.R - outC.R) > 30) brushMutated++;
                }
                if (brushMutated < 20)
                    throw new InvalidDataException("BrushMosaic did not mutate stroke path pixels (mutated=" + brushMutated + ")");

                // Verify RectBlackout darkened region
                Color blk = outBmp.GetPixel(280, 168);
                if (blk.R > 35 || blk.G > 35 || blk.B > 40)
                    throw new InvalidDataException("RectBlackout failed to darken ROI");

                // Verify RectBlur softened stripes
                int blurDiff = 0;
                for (int x = 256; x < 304; x += 2)
                {
                    if (Math.Abs(src.GetPixel(x, 95).R - outBmp.GetPixel(x, 95).R) > 25) blurDiff++;
                }
                if (blurDiff < 12)
                    throw new InvalidDataException("RectBlur failed to blur ROI");
            }

            // 2. Test selection-aware Undo/Redo after left+top selection resize -> 0px drift!
            int mosaicIdx = 11; // BrushMosaic
            float origScreenX = sel.Left + eng.GetAt(mosaicIdx).Points[0].X;
            float origScreenY = sel.Top + eng.GetAt(mosaicIdx).Points[0].Y;

            eng.PushUndoSnapshot(sel);
            int oldL = sel.Left, oldT = sel.Top;
            sel = new Rectangle(oldL - 42, oldT - 27, sel.Width + 42, sel.Height + 27);
            eng.OffsetAll(oldL - sel.Left, oldT - sel.Top);

            float resizedScreenX = sel.Left + eng.GetAt(mosaicIdx).Points[0].X;
            float resizedScreenY = sel.Top + eng.GetAt(mosaicIdx).Points[0].Y;
            if (Math.Abs(resizedScreenX - origScreenX) > 0.001f || Math.Abs(resizedScreenY - origScreenY) > 0.001f)
                throw new InvalidDataException("Selection resize drifted privacy pixel offset!");

            if (!eng.Undo(ref sel))
                throw new InvalidDataException("Undo failed after selection resize");
            if (sel.Left != 100 || sel.Top != 80)
                throw new InvalidDataException("Undo did not restore SelectionRect (got " + sel + ")");

            float undoneScreenX = sel.Left + eng.GetAt(mosaicIdx).Points[0].X;
            float undoneScreenY = sel.Top + eng.GetAt(mosaicIdx).Points[0].Y;
            if (Math.Abs(undoneScreenX - origScreenX) > 0.001f || Math.Abs(undoneScreenY - origScreenY) > 0.001f)
                throw new InvalidDataException("Undo after left/top selection resize drifted privacy offset!");

            if (!eng.Redo(ref sel) || sel.Left != 58 || sel.Top != 53)
                throw new InvalidDataException("Redo did not restore resized SelectionRect");
        }

        // 3. 60-frame 4K (3840x2160) drag benchmark: ZERO privacy layer rebuilds & ZERO LOH churn during arrow drag!
        using (var src4k = new Bitmap(3840, 2160, PixelFormat.Format32bppPArgb))
        using (var target4k = new Bitmap(3840, 2160, PixelFormat.Format32bppPArgb))
        using (var g4k = Graphics.FromImage(target4k))
        using (var eng4k = new SnipAnnotationEngineV2())
        {
            Rectangle clip4k = new Rectangle(0, 0, 3840, 2160);
            eng4k.Add(new SnipAnnotationItem { Kind = SnipAnnotationKind.RectBlur, Start = new PointF(200, 200), End = new PointF(700, 360), BrushRadius = 18f }, clip4k);
            eng4k.Add(new SnipAnnotationItem
            {
                Kind = SnipAnnotationKind.BrushMosaic,
                Points = new List<PointF> { new PointF(900, 400), new PointF(1400, 420) },
                BrushRadius = 18f
            }, clip4k);

            // Warm cache once (initial frame after privacy items added)
            var arrowDraft = new SnipAnnotationItem { Kind = SnipAnnotationKind.Arrow, Start = new PointF(100, 100), End = new PointF(300, 250), Color = Color.Red, StrokeWidth = 4f };
            eng4k.RenderOntoGraphics(g4k, src4k, clip4k, clip4k, arrowDraft, -1, -1, 1f, false);
            int rebuildsAfterWarm = eng4k.PrivacyCacheRebuildCount;
            if (rebuildsAfterWarm != 1)
                throw new InvalidDataException("Expected exactly 1 initial privacy cache build, got " + rebuildsAfterWarm);

            // Clip to realistic dirty update region or full 4K ensure-cache check across 60 mouse-move frames
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int gen2Before = GC.CollectionCount(2);

            Stopwatch sw = Stopwatch.StartNew();
            for (int f = 0; f < 60; f++)
            {
                arrowDraft.End = new PointF(300f + f * 24f, 250f + f * 12f);
                // Clip graphics to arrow dirty bounds (how WinForms invalidation / hardware blit updates changed area)
                g4k.SetClip(new Rectangle(80, 80, 1800, 950));
                eng4k.RenderOntoGraphics(g4k, src4k, clip4k, clip4k, arrowDraft, -1, -1, 1f, false);
            }
            sw.Stop();
            int gen2After = GC.CollectionCount(2);

            if (eng4k.PrivacyCacheRebuildCount != rebuildsAfterWarm)
                throw new InvalidDataException("4K arrow drag erroneously rebuilt privacy layer! count=" + eng4k.PrivacyCacheRebuildCount);
            if (gen2After != gen2Before)
                throw new InvalidDataException("4K arrow drag triggered Gen2/LOH GC churn! delta=" + (gen2After - gen2Before));

            Last4KDragAvgMs = sw.Elapsed.TotalMilliseconds / 60.0;
            if (Last4KDragAvgMs >= 8.0)
                throw new InvalidDataException("4K 60-frame drag exceeded 8ms/frame budget: " + Last4KDragAvgMs.ToString("F2", CultureInfo.InvariantCulture) + " ms");
        }
    }
}
