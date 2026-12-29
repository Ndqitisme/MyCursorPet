using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using Microsoft.Win32;

// Phase 0 Shared Contracts for MyCursorPet Snip V2, Vector Annotation V2,
// Scrolling Capture V2, and Two-Tier Offline OCR (Tier 1 WinRT + Tier 2 Manual Drop-In Pack).
// Strictly C# 5 compatible (.NET Framework 4.x csc.exe /warn:4 /unsafe) with zero naming collisions
// against legacy SnipTools.cs / ProductivityTools.cs so Phase 1 workers build side-by-side cleanly.

// ===================== 1. TOOLBAR & UI CONTRACTS =====================

public enum SnipPrimaryGroup
{
    None = 0,
    Shape = 1,
    Arrow = 2,
    Pen = 3,
    Privacy = 4,
    Step = 5,
    Text = 6
}

public enum SnipShapeVariant
{
    Rect = 0,
    RoundRect = 1,
    Ellipse = 2,
    Line = 3
}

public enum SnipArrowVariant
{
    Straight = 0,
    Curved = 1
}

public enum SnipPenVariant
{
    Freehand = 0,
    Highlighter = 1
}

public enum SnipPrivacyVariant
{
    BrushMosaic = 0,
    RectMosaic = 1,
    RectBlur = 2,
    RectBlackout = 3
}

public enum SnipTextVariant
{
    OutlinedClean = 0,
    PillCard = 1
}

public enum SnipActionId
{
    None = 0,
    TogglePetInCapture = 1,
    Ocr = 2,
    Translate = 3,
    ScrollCapture = 4,
    GifRecord = 5,
    Undo = 6,
    Redo = 7,
    Save = 8,
    SaveAs = 9,
    Pin = 10,
    QrShare = 11,
    Cancel = 12,
    ConfirmCopy = 13,
    ResetStepCounter = 14
}

public enum SnipIconId
{
    Rect = 0,
    RoundRect = 1,
    Ellipse = 2,
    Line = 3,
    Arrow = 4,
    CurvedArrow = 5,
    Pen = 6,
    Highlighter = 7,
    BrushMosaic = 8,
    Mosaic = 9,
    Blur = 10,
    Redact = 11,
    StepNumber = 12,
    Text = 13,
    TextOutlined = 14,
    TextCard = 15,
    Ocr = 16,
    Translate = 17,
    ScrollCapture = 18,
    Gif = 19,
    Undo = 20,
    Redo = 21,
    Save = 22,
    Pin = 23,
    Qr = 24,
    Copy = 25,
    Cancel = 26,
    Confirm = 27,
    ResetStep = 28
}

public sealed class SnipThemePalette
{
    public static readonly Color[] AnnotationColors =
    {
        Color.FromArgb(238, 62, 62),
        Color.FromArgb(234, 126, 54),
        Color.FromArgb(245, 198, 42),
        Color.FromArgb(46, 178, 108),
        Color.FromArgb(48, 136, 240),
        Color.FromArgb(148, 82, 232),
        Color.FromArgb(250, 250, 252),
        Color.FromArgb(28, 30, 38)
    };

    public static readonly float[] StrokeWidths = { 2f, 4f, 7f };
    public static readonly float[] TextFontSizes = { 16f, 22f, 30f };
    public static readonly float[] PrivacyBrushRadii = { 10f, 18f, 28f };

    public bool IsDark;
    public int StudioTheme;

    public Color SurfaceBg;
    public Color SubSurfaceBg;
    public Color SurfaceBorder;
    public Color ShadowNear;
    public Color ShadowMid;
    public Color ShadowFar;

    public Color BtnHoverBg;
    public Color BtnPressedBg;
    public Color ActiveBg;
    public Color ActiveBorder;
    public Color ActiveIcon;

    public Color IconPrimary;
    public Color IconDisabled;
    public Color GroupDivider;

    public Color CancelIcon;
    public Color CancelHoverBg;
    public Color ConfirmIcon;
    public Color ConfirmHoverBg;

    public Color Accent;
    public Color AccentSoft;
    public Color SelectionBorder;
    public Color HandleFill;
    public Color HandleBorder;
    public Color Scrim;

    public Color TooltipBg;
    public Color TooltipText;
    public Color TooltipShortcut;

    public Color PanelBg;
    public Color PanelSubtleBg;
    public Color PanelBorder;
    public Color TextPrimary;
    public Color TextMuted;

    public Color WarningBg;
    public Color WarningBorder;
    public Color WarningText;
    public Color DangerText;
    public Color SuccessBg;
    public Color SuccessText;

    public Color OcrBoxFill;
    public Color OcrBoxBorder;
    public Color OcrSelectionFill;
    public Color OcrSelectionBorder;

    public static bool DetectSystemDarkTheme()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                if (key != null)
                {
                    object val = key.GetValue("AppsUseLightTheme");
                    if (val is int) return ((int)val) == 0;
                }
            }
        }
        catch (Exception) { }
        return false;
    }

    public static SnipThemePalette Create(bool isDark, int studioTheme)
    {
        int theme = (studioTheme >= 0 && studioTheme <= 2) ? studioTheme : 0;
        var p = new SnipThemePalette { IsDark = isDark, StudioTheme = theme };

        if (!isDark)
        {
            p.SurfaceBg = Color.FromArgb(248, 250, 248, 245);
            p.SubSurfaceBg = Color.FromArgb(248, 255, 255, 255);
            p.SurfaceBorder = Color.FromArgb(255, 223, 217, 208);
            p.ShadowNear = Color.FromArgb(20, 24, 20, 16);
            p.ShadowMid = Color.FromArgb(13, 24, 20, 16);
            p.ShadowFar = Color.FromArgb(8, 24, 20, 16);

            p.BtnHoverBg = Color.FromArgb(255, 239, 234, 226);
            p.BtnPressedBg = Color.FromArgb(255, 229, 221, 210);
            p.IconPrimary = Color.FromArgb(255, 38, 35, 32);
            p.IconDisabled = Color.FromArgb(255, 171, 164, 156);
            p.GroupDivider = Color.FromArgb(255, 228, 222, 214);

            p.CancelIcon = Color.FromArgb(255, 204, 38, 54);
            p.CancelHoverBg = Color.FromArgb(255, 254, 236, 238);
            p.ConfirmIcon = Color.FromArgb(255, 15, 122, 64);
            p.ConfirmHoverBg = Color.FromArgb(255, 232, 248, 239);

            if (theme == 1) // Red Yarn
            {
                p.Accent = Color.FromArgb(255, 194, 58, 84);
                p.AccentSoft = Color.FromArgb(255, 252, 235, 237);
                p.ActiveBg = Color.FromArgb(255, 252, 235, 237);
                p.ActiveBorder = Color.FromArgb(255, 237, 168, 181);
                p.ActiveIcon = Color.FromArgb(255, 166, 38, 64);
            }
            else if (theme == 2) // Golden Cat
            {
                p.Accent = Color.FromArgb(255, 212, 154, 26);
                p.AccentSoft = Color.FromArgb(255, 253, 245, 222);
                p.ActiveBg = Color.FromArgb(255, 253, 245, 222);
                p.ActiveBorder = Color.FromArgb(255, 232, 202, 116);
                p.ActiveIcon = Color.FromArgb(255, 138, 93, 0);
            }
            else // Warm Amber (default)
            {
                p.Accent = Color.FromArgb(255, 234, 126, 54);
                p.AccentSoft = Color.FromArgb(255, 253, 238, 227);
                p.ActiveBg = Color.FromArgb(255, 253, 238, 227);
                p.ActiveBorder = Color.FromArgb(255, 244, 192, 149);
                p.ActiveIcon = Color.FromArgb(255, 184, 77, 20);
            }

            p.SelectionBorder = p.Accent;
            p.HandleFill = Color.FromArgb(255, 255, 255, 255);
            p.HandleBorder = p.Accent;
            p.Scrim = Color.FromArgb(112, 12, 14, 20);

            p.TooltipBg = Color.FromArgb(255, 34, 32, 30);
            p.TooltipText = Color.FromArgb(255, 250, 248, 245);
            p.TooltipShortcut = Color.FromArgb(255, 244, 164, 106);

            p.PanelBg = Color.FromArgb(255, 255, 253, 251);
            p.PanelSubtleBg = Color.FromArgb(255, 243, 239, 232);
            p.PanelBorder = Color.FromArgb(255, 226, 217, 206);
            p.TextPrimary = Color.FromArgb(255, 38, 32, 28);
            p.TextMuted = Color.FromArgb(255, 104, 93, 85);

            p.WarningBg = Color.FromArgb(255, 255, 246, 229);
            p.WarningBorder = Color.FromArgb(255, 232, 192, 120);
            p.WarningText = Color.FromArgb(255, 122, 75, 0);
            p.DangerText = Color.FromArgb(255, 197, 48, 48);
            p.SuccessBg = Color.FromArgb(255, 231, 247, 239);
            p.SuccessText = Color.FromArgb(255, 20, 122, 75);

            p.OcrBoxFill = Color.FromArgb(36, p.Accent.R, p.Accent.G, p.Accent.B);
            p.OcrBoxBorder = Color.FromArgb(120, p.Accent.R, p.Accent.G, p.Accent.B);
            p.OcrSelectionFill = Color.FromArgb(92, 48, 136, 240);
            p.OcrSelectionBorder = Color.FromArgb(220, 48, 136, 240);
            return p;
        }

        // Dark Mode (designed separately for depth and contrast — never auto-inverted)
        p.SurfaceBg = Color.FromArgb(246, 30, 32, 40);
        p.SubSurfaceBg = Color.FromArgb(248, 37, 40, 50);
        p.SurfaceBorder = Color.FromArgb(255, 56, 60, 74);
        p.ShadowNear = Color.FromArgb(72, 0, 0, 0);
        p.ShadowMid = Color.FromArgb(46, 0, 0, 0);
        p.ShadowFar = Color.FromArgb(26, 0, 0, 0);

        p.BtnHoverBg = Color.FromArgb(255, 46, 50, 64);
        p.BtnPressedBg = Color.FromArgb(255, 56, 61, 78);
        p.IconPrimary = Color.FromArgb(255, 240, 238, 235);
        p.IconDisabled = Color.FromArgb(255, 99, 104, 120);
        p.GroupDivider = Color.FromArgb(255, 54, 58, 72);

        p.CancelIcon = Color.FromArgb(255, 255, 114, 122);
        p.CancelHoverBg = Color.FromArgb(255, 54, 30, 36);
        p.ConfirmIcon = Color.FromArgb(255, 40, 199, 111);
        p.ConfirmHoverBg = Color.FromArgb(255, 30, 56, 43);

        if (theme == 1) // Red Yarn
        {
            p.Accent = Color.FromArgb(255, 235, 107, 132);
            p.AccentSoft = Color.FromArgb(255, 59, 32, 40);
            p.ActiveBg = Color.FromArgb(255, 59, 32, 40);
            p.ActiveBorder = Color.FromArgb(255, 140, 59, 78);
            p.ActiveIcon = Color.FromArgb(255, 246, 138, 159);
        }
        else if (theme == 2) // Golden Cat
        {
            p.Accent = Color.FromArgb(255, 240, 194, 75);
            p.AccentSoft = Color.FromArgb(255, 58, 48, 26);
            p.ActiveBg = Color.FromArgb(255, 58, 48, 26);
            p.ActiveBorder = Color.FromArgb(255, 138, 110, 38);
            p.ActiveIcon = Color.FromArgb(255, 247, 209, 106);
        }
        else // Warm Amber (default)
        {
            p.Accent = Color.FromArgb(255, 240, 140, 70);
            p.AccentSoft = Color.FromArgb(255, 58, 40, 30);
            p.ActiveBg = Color.FromArgb(255, 58, 40, 30);
            p.ActiveBorder = Color.FromArgb(255, 140, 79, 39);
            p.ActiveIcon = Color.FromArgb(255, 246, 158, 94);
        }

        p.SelectionBorder = p.Accent;
        p.HandleFill = Color.FromArgb(255, 255, 255, 255);
        p.HandleBorder = p.Accent;
        p.Scrim = Color.FromArgb(133, 8, 10, 16);

        p.TooltipBg = Color.FromArgb(255, 245, 243, 239);
        p.TooltipText = Color.FromArgb(255, 28, 30, 38);
        p.TooltipShortcut = Color.FromArgb(255, 184, 77, 20);

        p.PanelBg = Color.FromArgb(255, 34, 32, 42);
        p.PanelSubtleBg = Color.FromArgb(255, 44, 42, 54);
        p.PanelBorder = Color.FromArgb(255, 58, 55, 71);
        p.TextPrimary = Color.FromArgb(255, 243, 239, 234);
        p.TextMuted = Color.FromArgb(255, 178, 170, 191);

        p.WarningBg = Color.FromArgb(255, 56, 43, 25);
        p.WarningBorder = Color.FromArgb(255, 122, 90, 40);
        p.WarningText = Color.FromArgb(255, 247, 202, 122);
        p.DangerText = Color.FromArgb(255, 248, 113, 113);
        p.SuccessBg = Color.FromArgb(255, 23, 51, 38);
        p.SuccessText = Color.FromArgb(255, 74, 222, 128);

        p.OcrBoxFill = Color.FromArgb(44, p.Accent.R, p.Accent.G, p.Accent.B);
        p.OcrBoxBorder = Color.FromArgb(140, p.Accent.R, p.Accent.G, p.Accent.B);
        p.OcrSelectionFill = Color.FromArgb(110, 68, 156, 255);
        p.OcrSelectionBorder = Color.FromArgb(235, 96, 176, 255);
        return p;
    }

    public static double RelativeLuminance(Color c)
    {
        double r = SrgbToLinear(c.R / 255.0);
        double g = SrgbToLinear(c.G / 255.0);
        double b = SrgbToLinear(c.B / 255.0);
        return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    }

    static double SrgbToLinear(double v)
    {
        return v <= 0.03928 ? (v / 12.92) : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    public static double ContrastRatio(Color fg, Color bg)
    {
        double l1 = RelativeLuminance(fg);
        double l2 = RelativeLuminance(bg);
        if (l1 < l2) { double t = l1; l1 = l2; l2 = t; }
        return (l1 + 0.05) / (l2 + 0.05);
    }
}

public sealed class SnipToolbarState
{
    public SnipPrimaryGroup ActiveGroup;
    public SnipShapeVariant ShapeVar;
    public SnipArrowVariant ArrowVar;
    public SnipPenVariant PenVar;
    public SnipPrivacyVariant PrivacyVar;
    public SnipTextVariant TextVar;

    public int StrokeStep;
    public int ColorIndex;
    public int NextStepNumber;
    public bool CanUndo;
    public bool CanRedo;
    public bool StandaloneEditMode;
    public bool OcrModeActive;
    public bool TranslateModeActive;
    public bool IncludePetInCapture;
    public bool IsDarkTheme;
    public int StudioTheme;
    public float Dpi;
    public int LangId;
    public int CoatId;

    // When user clicks an existing annotation while ActiveGroup == None,
    // sub-toolbar can reflect that selected item's group for live color/size edits.
    public bool HasSelectedAnnotation;
    public SnipPrimaryGroup SelectedAnnotationGroup;

    public SnipToolbarState()
    {
        ActiveGroup = SnipPrimaryGroup.None;
        ShapeVar = SnipShapeVariant.Rect;
        ArrowVar = SnipArrowVariant.Straight;
        PenVar = SnipPenVariant.Freehand;
        PrivacyVar = SnipPrivacyVariant.BrushMosaic;
        TextVar = SnipTextVariant.OutlinedClean;
        StrokeStep = 1;
        ColorIndex = 0;
        NextStepNumber = 1;
        Dpi = 1f;
    }

    public SnipPrimaryGroup EffectiveSubBarGroup()
    {
        if (ActiveGroup != SnipPrimaryGroup.None) return ActiveGroup;
        if (HasSelectedAnnotation && SelectedAnnotationGroup != SnipPrimaryGroup.None) return SelectedAnnotationGroup;
        return SnipPrimaryGroup.None;
    }

    public Color ResolveActiveColor()
    {
        Color[] pal = SnipThemePalette.AnnotationColors;
        int idx = (ColorIndex >= 0 && ColorIndex < pal.Length) ? ColorIndex : 0;
        return pal[idx];
    }

    public float ResolveStrokeWidth()
    {
        float[] steps = SnipThemePalette.StrokeWidths;
        int idx = (StrokeStep >= 0 && StrokeStep < steps.Length) ? StrokeStep : 1;
        return steps[idx];
    }

    public float ResolveTextFontSize()
    {
        float[] sizes = SnipThemePalette.TextFontSizes;
        int idx = (StrokeStep >= 0 && StrokeStep < sizes.Length) ? StrokeStep : 1;
        return sizes[idx];
    }

    public float ResolvePrivacyBrushRadius()
    {
        float[] radii = SnipThemePalette.PrivacyBrushRadii;
        int idx = (StrokeStep >= 0 && StrokeStep < radii.Length) ? StrokeStep : 1;
        return radii[idx];
    }

    public SnipAnnotationKind ResolveActiveAnnotationKind()
    {
        switch (ActiveGroup)
        {
            case SnipPrimaryGroup.Shape:
                if (ShapeVar == SnipShapeVariant.RoundRect) return SnipAnnotationKind.RoundRect;
                if (ShapeVar == SnipShapeVariant.Ellipse) return SnipAnnotationKind.Ellipse;
                if (ShapeVar == SnipShapeVariant.Line) return SnipAnnotationKind.Line;
                return SnipAnnotationKind.Rect;
            case SnipPrimaryGroup.Arrow:
                return ArrowVar == SnipArrowVariant.Curved ? SnipAnnotationKind.CurvedArrow : SnipAnnotationKind.Arrow;
            case SnipPrimaryGroup.Pen:
                return PenVar == SnipPenVariant.Highlighter ? SnipAnnotationKind.Highlighter : SnipAnnotationKind.Freehand;
            case SnipPrimaryGroup.Privacy:
                if (PrivacyVar == SnipPrivacyVariant.RectMosaic) return SnipAnnotationKind.RectMosaic;
                if (PrivacyVar == SnipPrivacyVariant.RectBlur) return SnipAnnotationKind.RectBlur;
                if (PrivacyVar == SnipPrivacyVariant.RectBlackout) return SnipAnnotationKind.RectBlackout;
                return SnipAnnotationKind.BrushMosaic;
            case SnipPrimaryGroup.Step:
                return SnipAnnotationKind.StepNumber;
            case SnipPrimaryGroup.Text:
                return TextVar == SnipTextVariant.PillCard ? SnipAnnotationKind.TextCard : SnipAnnotationKind.TextOutlined;
            default:
                return SnipAnnotationKind.Rect;
        }
    }
}

public enum SnipToolbarHitKind
{
    None = 0,
    PrimaryGroup = 1,
    Action = 2,
    SubVariant = 3,
    StrokeStep = 4,
    ColorSwatch = 5,
    SubAction = 6
}

public struct SnipToolbarHit
{
    public SnipToolbarHitKind Kind;
    public SnipPrimaryGroup Group;
    public SnipActionId Action;
    public int VariantIndex;
    public SnipIconId Icon;
    public RectangleF Bounds;
    public bool Enabled;
    public bool Active;
    public bool HasSubMenuIndicator;
    public string TooltipTitle;
    public string TooltipShortcut;

    public bool IsEmpty { get { return Kind == SnipToolbarHitKind.None; } }
}

public sealed class SnipToolbarLayout
{
    public RectangleF MainBarRect;
    public RectangleF SubBarRect;
    public RectangleF PetBadgeRect;
    public bool SubBarVisible;
    public bool SubBarAboveMain;

    public readonly List<SnipToolbarHit> MainItems = new List<SnipToolbarHit>(20);
    public readonly List<SnipToolbarHit> SubItems = new List<SnipToolbarHit>(20);
    public readonly List<float> MainDividerXs = new List<float>(4);
    public readonly List<float> SubDividerXs = new List<float>(4);

    public bool Contains(PointF pt)
    {
        if (MainBarRect.Contains(pt)) return true;
        if (SubBarVisible && SubBarRect.Contains(pt)) return true;
        return false;
    }

    public SnipToolbarHit HitTest(PointF pt)
    {
        if (MainBarRect.Contains(pt))
        {
            for (int i = 0; i < MainItems.Count; i++)
                if (MainItems[i].Bounds.Contains(pt)) return MainItems[i];
        }
        if (SubBarVisible && SubBarRect.Contains(pt))
        {
            for (int i = 0; i < SubItems.Count; i++)
                if (SubItems[i].Bounds.Contains(pt)) return SubItems[i];
        }
        return new SnipToolbarHit();
    }
}

// ===================== 2. ANNOTATION V2 CONTRACTS =====================

public enum SnipAnnotationKind
{
    Rect = 0,
    RoundRect = 1,
    Ellipse = 2,
    Line = 3,
    Arrow = 4,
    CurvedArrow = 5,
    Freehand = 6,
    Highlighter = 7,
    BrushMosaic = 8,
    RectMosaic = 9,
    RectBlur = 10,
    RectBlackout = 11,
    StepNumber = 12,
    TextOutlined = 13,
    TextCard = 14
}

public sealed class SnipAnnotationItem
{
    public int Id;
    public SnipAnnotationKind Kind;
    public PointF Start;
    public PointF End;
    public PointF ControlPoint;
    public bool HasCustomControlPoint;
    public List<PointF> Points;
    public Color Color;
    public float StrokeWidth;
    public float FontSize;
    public float BrushRadius;
    public int StepNum;
    public string Text;
    public string FontFamily;

    public SnipAnnotationItem()
    {
        Color = SnipThemePalette.AnnotationColors[0];
        StrokeWidth = 4f;
        FontSize = 22f;
        BrushRadius = 18f;
    }

    public SnipAnnotationItem Clone()
    {
        var c = new SnipAnnotationItem
        {
            Id = Id,
            Kind = Kind,
            Start = Start,
            End = End,
            ControlPoint = ControlPoint,
            HasCustomControlPoint = HasCustomControlPoint,
            Color = Color,
            StrokeWidth = StrokeWidth,
            FontSize = FontSize,
            BrushRadius = BrushRadius,
            StepNum = StepNum,
            Text = Text,
            FontFamily = FontFamily
        };
        if (Points != null) c.Points = new List<PointF>(Points);
        return c;
    }

    public void Offset(float dx, float dy)
    {
        Start = new PointF(Start.X + dx, Start.Y + dy);
        End = new PointF(End.X + dx, End.Y + dy);
        if (HasCustomControlPoint)
            ControlPoint = new PointF(ControlPoint.X + dx, ControlPoint.Y + dy);
        if (Points != null)
        {
            for (int i = 0; i < Points.Count; i++)
                Points[i] = new PointF(Points[i].X + dx, Points[i].Y + dy);
        }
    }

    public bool IsPrivacyKind()
    {
        return Kind == SnipAnnotationKind.BrushMosaic
            || Kind == SnipAnnotationKind.RectMosaic
            || Kind == SnipAnnotationKind.RectBlur
            || Kind == SnipAnnotationKind.RectBlackout;
    }

    public bool IsTextKind()
    {
        return Kind == SnipAnnotationKind.TextOutlined || Kind == SnipAnnotationKind.TextCard;
    }

    public SnipPrimaryGroup GetPrimaryGroup()
    {
        switch (Kind)
        {
            case SnipAnnotationKind.Rect:
            case SnipAnnotationKind.RoundRect:
            case SnipAnnotationKind.Ellipse:
            case SnipAnnotationKind.Line:
                return SnipPrimaryGroup.Shape;
            case SnipAnnotationKind.Arrow:
            case SnipAnnotationKind.CurvedArrow:
                return SnipPrimaryGroup.Arrow;
            case SnipAnnotationKind.Freehand:
            case SnipAnnotationKind.Highlighter:
                return SnipPrimaryGroup.Pen;
            case SnipAnnotationKind.BrushMosaic:
            case SnipAnnotationKind.RectMosaic:
            case SnipAnnotationKind.RectBlur:
            case SnipAnnotationKind.RectBlackout:
                return SnipPrimaryGroup.Privacy;
            case SnipAnnotationKind.StepNumber:
                return SnipPrimaryGroup.Step;
            case SnipAnnotationKind.TextOutlined:
            case SnipAnnotationKind.TextCard:
                return SnipPrimaryGroup.Text;
            default:
                return SnipPrimaryGroup.None;
        }
    }
}

public sealed class SnipUndoSnapshot
{
    public Rectangle SelectionRect;
    public List<SnipAnnotationItem> Items;
    public int NextStepNumber;

    public SnipUndoSnapshot()
    {
        Items = new List<SnipAnnotationItem>();
        NextStepNumber = 1;
    }

    public SnipUndoSnapshot Clone()
    {
        var snap = new SnipUndoSnapshot
        {
            SelectionRect = SelectionRect,
            NextStepNumber = NextStepNumber,
            Items = new List<SnipAnnotationItem>(Items != null ? Items.Count : 0)
        };
        if (Items != null)
        {
            for (int i = 0; i < Items.Count; i++)
                snap.Items.Add(Items[i].Clone());
        }
        return snap;
    }
}

public interface ISnipAnnotationStore
{
    int Count { get; }
    bool CanUndo { get; }
    bool CanRedo { get; }
    int NextStepNumber { get; }
    SnipAnnotationItem GetAt(int index);
    void PushUndoSnapshot(Rectangle selectionRect);
    void Add(SnipAnnotationItem item, Rectangle selectionRect);
    void RemoveAt(int index, Rectangle selectionRect);
    void Clear(Rectangle selectionRect);
    void ResetStepNumber(int startAt);
    void OffsetAll(float dx, float dy);
    bool Undo(ref Rectangle selectionRect);
    bool Redo(ref Rectangle selectionRect);
    int HitTest(PointF imagePt, float hitRadiusPx);
}

public sealed class SnipCallbacks
{
    public Action<Bitmap, OcrLangMode, Action<OcrDocumentResult>> RequestOcrAsync;
    public Action<OcrDocumentResult, string, Action<OcrDocumentResult>> RequestTranslateAsync;
    public Action RequestOpenOcrFolder;
    public Func<OcrPackStatus> RequestRescanOcrPack;
    public Func<OcrPackStatus> QueryOcrPackStatus;
    public Func<OcrTranslationConfig> GetTranslationConfig;
    public Action<OcrTranslationConfig> SaveTranslationConfig;

    public Action<Bitmap, string> RequestQrShare;
    public Action<Rectangle> RequestGifRecord;
    public Action<Rectangle> RequestScrollCapture;
    public Action<Bitmap, Point> RequestPinBitmap;
    public Action<string> RequestPinStickyNote;
    public Action RequestToggleIncludePet;
    public Action PlayShutterSound;
    public Action<string> NotifyStatus;
}

// ===================== 3. TWO-TIER OCR & TRANSLATE CONTRACTS =====================

public enum OcrLangMode
{
    Auto = 0,
    Vietnamese = 1,
    Chinese = 2,
    English = 3
}

public enum OcrTierKind
{
    Tier1WinRt = 1,
    Tier2NeuralOffline = 2
}

public enum OcrPackBackendKind
{
    None = 0,
    OnnxDualPipeline = 1,
    Tesseract5Native = 2
}

public sealed class OcrWordBox
{
    public string Text;
    public RectangleF ImageRect;
    public float Confidence;
}

public sealed class OcrLineBox
{
    public string Text;
    public string TranslatedText;
    public RectangleF ImageRect;
    public float Confidence;
    public List<OcrWordBox> Words;

    public OcrLineBox()
    {
        Words = new List<OcrWordBox>();
    }
}

public sealed class OcrPackStatus
{
    public bool IsInstalled;
    public OcrPackBackendKind BackendKind;
    public string ActiveBackendName;
    public string InstalledPath;
    public string PortableFolderPath;
    public string LocalAppDataFolderPath;
    public string PreferredDropFolderPath;

    public bool SupportsVietnamese;
    public bool SupportsChinese;
    public bool SupportsEnglish;

    public List<string> MissingFiles;
    public List<string> PresentFiles;
    public string IntegrityError;
    public string HumanGuide;
    public DateTime LastScannedUtc;

    public OcrPackStatus()
    {
        ActiveBackendName = "";
        InstalledPath = "";
        PortableFolderPath = "";
        LocalAppDataFolderPath = "";
        PreferredDropFolderPath = "";
        MissingFiles = new List<string>();
        PresentFiles = new List<string>();
        IntegrityError = "";
        HumanGuide = "";
    }

    public static string GetPortableFolderPath()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        if (string.IsNullOrEmpty(baseDir)) baseDir = ".";
        return Path.Combine(baseDir.TrimEnd('\\', '/'), "ocr");
    }

    public static string GetLocalAppDataFolderPath()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "MyCursorPet", "ocr");
    }

    public static OcrPackStatus CreateDefaultPaths()
    {
        string portable = GetPortableFolderPath();
        string local = GetLocalAppDataFolderPath();
        return new OcrPackStatus
        {
            PortableFolderPath = portable,
            LocalAppDataFolderPath = local,
            PreferredDropFolderPath = Directory.Exists(portable) ? portable : local,
            ActiveBackendName = "Windows OCR (Tier 1)",
            SupportsEnglish = true,
            LastScannedUtc = DateTime.UtcNow
        };
    }

    public OcrPackStatus Clone()
    {
        var c = new OcrPackStatus
        {
            IsInstalled = IsInstalled,
            BackendKind = BackendKind,
            ActiveBackendName = ActiveBackendName,
            InstalledPath = InstalledPath,
            PortableFolderPath = PortableFolderPath,
            LocalAppDataFolderPath = LocalAppDataFolderPath,
            PreferredDropFolderPath = PreferredDropFolderPath,
            SupportsVietnamese = SupportsVietnamese,
            SupportsChinese = SupportsChinese,
            SupportsEnglish = SupportsEnglish,
            MissingFiles = new List<string>(MissingFiles != null ? MissingFiles : new List<string>()),
            PresentFiles = new List<string>(PresentFiles != null ? PresentFiles : new List<string>()),
            IntegrityError = IntegrityError,
            HumanGuide = HumanGuide,
            LastScannedUtc = LastScannedUtc
        };
        return c;
    }
}

public interface IOcrPackLocator
{
    string PortableFolderPath { get; }
    string LocalAppDataFolderPath { get; }
    OcrPackStatus GetStatus();
    OcrPackStatus Rescan();
    string OpenOcrFolder();
}

public sealed class OcrDocumentResult
{
    public int RequestId;
    public OcrTierKind TierUsed;
    public OcrPackBackendKind BackendKind;
    public string BackendDisplayName;
    public OcrLangMode LanguageMode;
    public string DetectedLanguageTag;
    public string FullText;
    public string TranslatedFullText;
    public string WarningBanner;
    public bool SuggestTier2Pack;
    public string ErrorMessage;
    public long ElapsedMs;
    public int SourceWidth;
    public int SourceHeight;
    public List<OcrLineBox> Lines;

    public OcrDocumentResult()
    {
        TierUsed = OcrTierKind.Tier1WinRt;
        BackendDisplayName = "";
        DetectedLanguageTag = "";
        FullText = "";
        TranslatedFullText = "";
        WarningBanner = "";
        ErrorMessage = "";
        Lines = new List<OcrLineBox>();
    }

    public bool HasText
    {
        get { return !string.IsNullOrWhiteSpace(FullText); }
    }
}

public interface IOcrBackend
{
    OcrTierKind Tier { get; }
    OcrPackBackendKind BackendKind { get; }
    string DisplayName { get; }
    bool IsAvailable { get; }
    OcrDocumentResult Recognize(Bitmap sourceImage, OcrLangMode mode, int requestId);
}

public sealed class OcrTranslationConfig
{
    public bool UserConsented;
    public string TargetLangCode;
    public string CustomEndpointUrl;
    public string ApiKey;
    public int TimeoutMs;

    public OcrTranslationConfig()
    {
        UserConsented = false;
        TargetLangCode = "";
        CustomEndpointUrl = "";
        ApiKey = "";
        TimeoutMs = 12000;
    }

    public OcrTranslationConfig Clone()
    {
        return new OcrTranslationConfig
        {
            UserConsented = UserConsented,
            TargetLangCode = TargetLangCode,
            CustomEndpointUrl = CustomEndpointUrl,
            ApiKey = ApiKey,
            TimeoutMs = TimeoutMs
        };
    }

    public static string DefaultTargetForUiLang(int langId)
    {
        if (langId >= 0 && langId < Locale.Codes.Length)
            return Locale.Codes[langId];
        return "en";
    }
}

// ===================== 4. SCROLL CAPTURE V2 CONTRACTS =====================

public enum ScrollCaptureMode
{
    AutoScroll = 0,
    ManualScroll = 1
}

public enum ScrollCapturePhase
{
    Idle = 0,
    Running = 1,
    WaitingForManualScroll = 2,
    Completed = 3,
    Cancelled = 4,
    Error = 5
}

public sealed class ScrollCaptureStatus
{
    public ScrollCapturePhase Phase;
    public ScrollCaptureMode Mode;
    public int FrameCount;
    public int StitchedWidth;
    public int StitchedHeight;
    public int MaxHeightLimit;
    public int MaxFrameLimit;
    public int LastOverlapPx;
    public bool HitBottomOrLimit;
    public string StatusMessage;
    public string ErrorMessage;

    public ScrollCaptureStatus()
    {
        MaxHeightLimit = 24000;
        MaxFrameLimit = 80;
        StatusMessage = "";
        ErrorMessage = "";
    }
}

public sealed class ScrollCaptureCallbacks
{
    // PreviewBitmap is a snapshot for live preview; handler must not retain after returning unless cloned.
    public Action<Bitmap, ScrollCaptureStatus> OnPreviewUpdated;
    public Action<ScrollCaptureStatus> OnStatusChanged;
    // Ownership of the final stitched Bitmap transfers to the receiver.
    public Action<Bitmap> OnCompleted;
    public Action OnCancelled;
    public Action<string> OnError;
    // True hides the 3D pet while grabbing frames; false restores visibility.
    public Action<bool> OnCaptureVisibilityRequested;
}

// ===================== 5. 20-LANGUAGE LOCALIZATION HELPER =====================

public sealed partial class SnipUiStrings
{
    public string FontFamily;
    public string SizeDimFormat;
    public string CopiedToast;
    public string CopiedShort;
    public string SavedToast;
    public string PinnedToast;
    public string SaveErrorMsg;
    public string LoupeHint;

    // Primary toolbar tooltips
    public string TipPetIncludeOn;
    public string TipPetIncludeOff;
    public string TipGroupShape;
    public string TipGroupArrow;
    public string TipGroupPen;
    public string TipGroupPrivacy;
    public string TipGroupStep;
    public string TipGroupText;

    // Sub-toolbar tooltips
    public string TipShapeRect;
    public string TipShapeRoundRect;
    public string TipShapeEllipse;
    public string TipShapeLine;
    public string TipArrowStraight;
    public string TipArrowCurved;
    public string TipPenFreehand;
    public string TipPenHighlighter;
    public string TipPrivacyBrushMosaic;
    public string TipPrivacyRectMosaic;
    public string TipPrivacyRectBlur;
    public string TipPrivacyRectBlackout;
    public string TipStepReset;
    public string TipTextOutlined;
    public string TipTextCard;
    public string TipSizeSmall;
    public string TipSizeMedium;
    public string TipSizeLarge;

    // Smart & Action tooltips
    public string TipActionOcr;
    public string TipActionTranslate;
    public string TipActionScroll;
    public string TipActionGif;
    public string TipActionUndo;
    public string TipActionRedo;
    public string TipActionSave;
    public string TipActionPin;
    public string TipActionQr;
    public string TipActionCancel;
    public string TipActionConfirm;

    // Scroll Capture V2
    public string ScrollTitle;
    public string ScrollAutoHint;
    public string ScrollManualHint;
    public string ScrollDoneBtn;
    public string ScrollCancelBtn;
    public string ScrollProgressFormat;
    public string ScrollLimitReached;
    public string ScrollErrorMsg;

    // OCR Overlay, Side Panel & Manual Tier 2 Drop-In Pack
    public string OcrPanelTitle;
    public string OcrScanning;
    public string OcrNoTextFound;
    public string OcrLangAuto;
    public string OcrLangVietnamese;
    public string OcrLangChinese;
    public string OcrLangEnglish;
    public string OcrCopyAllBtn;
    public string OcrCopySelectionBtn;
    public string OcrPinNoteBtn;
    public string OcrTranslateBtn;
    public string OcrCloseBtn;
    public string OcrHoldOriginalBtn;
    public string OcrTier1Badge;
    public string OcrTier2Badge;
    public string OcrTier1ChipShort;
    public string OcrTier2ChipShort;
    public string OcrTier2PromptVi;
    public string OcrOpenFolderBtn;
    public string OcrRescanBtn;
    public string OcrPackReadyFormat;
    public string OcrPackMissingFormat;
    public string OcrPackCorruptFormat;
    public string OcrPackGuideBody;
    public string OcrGuideHeaderFolders;
    public string OcrGuideHeaderOnnx;
    public string OcrGuideHeaderTess;
    public string OcrGuideHeaderIntegrity;
    public string OcrGuideHeaderMissing;

    // Opt-in Translation
    public string TranslateConfirmTitle;
    public string TranslateConfirmBody;
    public string TranslateAllowBtn;
    public string TranslateCancelBtn;
    public string TranslateInProgress;
    public string TranslateErrorPrefix;
    public string TranslateOriginalLabel;
    public string TranslateResultLabel;
    public string TranslateEndpointLabel;
    public string TranslateApiKeyLabel;

    // Pin & History V2 strings
    public string PinMenuOcr;
    public string PinMenuTranslate;
    public string PinMenuCopy;
    public string PinMenuSaveAs;
    public string PinMenuDragPng;
    public string PinMenuRotate;
    public string PinMenuFlip;
    public string PinMenuReAnnotate;
    public string PinMenuQrShare;
    public string PinMenuOpacityFormat;
    public string PinMenuCollapse;
    public string PinMenuClose;
    public string PinCollapsedLabel;
    public string HistoryTitle;
    public string HistoryOpenFolderBtn;
    public string HistoryRefreshBtn;
    public string HistoryEmptyFormat;
    public string HistoryPinBtn;
    public string HistoryCopyBtn;
    public string HistoryEditBtn;
    public string HistoryDeleteConfirm;

    static readonly SnipUiStrings[] Table =
    {
        // 0: Vietnamese (vi)
        new SnipUiStrings
        {
            FontFamily = "Segoe UI",
            SizeDimFormat = "{0} × {1} px",
            CopiedToast = "Đã sao chép vào Clipboard",
            CopiedShort = "Đã chép",
            SavedToast = "Đã lưu ảnh chụp",
            PinnedToast = "Đã ghim lên màn hình",
            SaveErrorMsg = "Không thể lưu ảnh. Kiểm tra dung lượng đĩa và quyền ghi thư mục, sau đó lưu lại.",
            LoupeHint = "C: Sao chép mã màu · Cuộn: Đổi vùng cửa sổ",

            TipPetIncludeOn = "Chụp kèm thú cưng: Đang bật — Nhấp để tắt",
            TipPetIncludeOff = "Chụp kèm thú cưng: Đang tắt — Nhấp để bật",
            TipGroupShape = "Hình khối",
            TipGroupArrow = "Mũi tên",
            TipGroupPen = "Bút vẽ",
            TipGroupPrivacy = "Làm mờ & Che thông tin",
            TipGroupStep = "Đánh số bước",
            TipGroupText = "Chữ",

            TipShapeRect = "Hình chữ nhật",
            TipShapeRoundRect = "Hình chữ nhật bo góc",
            TipShapeEllipse = "Hình elip / tròn",
            TipShapeLine = "Đường thẳng",
            TipArrowStraight = "Mũi tên thẳng",
            TipArrowCurved = "Mũi tên cong",
            TipPenFreehand = "Bút nét đặc",
            TipPenHighlighter = "Bút dạ quang",
            TipPrivacyBrushMosaic = "Cọ quét Mosaic",
            TipPrivacyRectMosaic = "Khung Mosaic",
            TipPrivacyRectBlur = "Khung làm mờ Gaussian",
            TipPrivacyRectBlackout = "Khung che đen",
            TipStepReset = "Đặt lại số bước về 1",
            TipTextOutlined = "Chữ viền tách nền",
            TipTextCard = "Chữ đóng thẻ nền mờ",
            TipSizeSmall = "Cỡ nhỏ",
            TipSizeMedium = "Cỡ vừa",
            TipSizeLarge = "Cỡ lớn",

            TipActionOcr = "Trích xuất chữ (OCR)",
            TipActionTranslate = "Dịch văn bản",
            TipActionScroll = "Chụp cuộn dọc",
            TipActionGif = "Quay ảnh động GIF",
            TipActionUndo = "Hoàn tác",
            TipActionRedo = "Làm lại",
            TipActionSave = "Lưu tệp (Shift+Nhấp: Lưu thành)",
            TipActionPin = "Ghim lên màn hình",
            TipActionQr = "Chia sẻ QR nội mạng",
            TipActionCancel = "Hủy",
            TipActionConfirm = "Xác nhận và sao chép",

            ScrollTitle = "Chụp cuộn dọc",
            ScrollAutoHint = "Đang tự động cuộn. Nhấn Enter để dừng và lưu kết quả.",
            ScrollManualHint = "Chế độ cuộn thủ công: lăn chuột trong khung chọn để nối tiếp.",
            ScrollDoneBtn = "Hoàn tất",
            ScrollCancelBtn = "Hủy",
            ScrollProgressFormat = "{0} khung · {1} × {2} px",
            ScrollLimitReached = "Đã đạt giới hạn chiều cao chụp cuộn.",
            ScrollErrorMsg = "Không thể chụp vùng đã chọn. Đóng cửa sổ này và thử lại.",

            OcrPanelTitle = "Trích xuất chữ (OCR)",
            OcrScanning = "Đang nhận diện văn bản…",
            OcrNoTextFound = "Không phát hiện văn bản trong vùng chọn.",
            OcrLangAuto = "Tự động",
            OcrLangVietnamese = "Tiếng Việt",
            OcrLangChinese = "中文",
            OcrLangEnglish = "English",
            OcrCopyAllBtn = "Sao chép tất cả",
            OcrCopySelectionBtn = "Sao chép vùng chọn",
            OcrPinNoteBtn = "Ghim ghi chú",
            OcrTranslateBtn = "Dịch",
            OcrCloseBtn = "Đóng",
            OcrHoldOriginalBtn = "Giữ để xem ảnh gốc",
            OcrTier1Badge = "Windows OCR (Tầng 1)",
            OcrTier2Badge = "OCR Neural ngoại tuyến (Tầng 2)",
            OcrTier1ChipShort = "Windows OCR",
            OcrTier2ChipShort = "Neural OCR T2",
            OcrTier2PromptVi = "Windows OCR không có bộ nhận diện tiếng Việt có dấu. Chép gói OCR Tầng 2 vào thư mục OCR rồi bấm \"Quét lại gói\".",
            OcrOpenFolderBtn = "Mở thư mục OCR",
            OcrRescanBtn = "Quét lại gói",
            OcrPackReadyFormat = "Đang dùng: {0}",
            OcrPackMissingFormat = "Chưa cài gói OCR Tầng 2. Chép tệp vào: {0}",
            OcrPackCorruptFormat = "Gói OCR không hợp lệ: {0}. Kiểm tra lại tệp rồi bấm \"Quét lại gói\".",
            OcrPackGuideBody = "Đặt các tệp gói OCR ngoại tuyến vào thư mục \"ocr\" cạnh MyCursorPet.exe (bản di động) hoặc thư mục %LocalAppData%\\MyCursorPet\\ocr\\, sau đó bấm \"Quét lại gói\" để kích hoạt ngay.",
            OcrGuideHeaderFolders = "Thứ tự tìm thư mục (MyCursorPet.exe giữ ~2 MB):",
            OcrGuideHeaderOnnx = "Bố cục A — ONNX Neural Pipeline (Khuyến nghị, 134/134 chữ Việt + CJK):",
            OcrGuideHeaderTess = "Bố cục B — Tesseract 5 Native (Dự phòng):",
            OcrGuideHeaderIntegrity = "Cảnh báo toàn vẹn:",
            OcrGuideHeaderMissing = "Tệp còn thiếu trong thư mục đang quét:",

            TranslateConfirmTitle = "Xác nhận gửi văn bản để dịch",
            TranslateConfirmBody = "Tính năng Dịch gửi phần văn bản đã trích xuất (không gửi hình ảnh) tới dịch vụ dịch thuật trực tuyến. Chọn \"Cho phép & Dịch\" để tiếp tục.",
            TranslateAllowBtn = "Cho phép & Dịch",
            TranslateCancelBtn = "Hủy",
            TranslateInProgress = "Đang dịch văn bản…",
            TranslateErrorPrefix = "Không thể dịch văn bản: ",
            TranslateOriginalLabel = "Văn bản gốc",
            TranslateResultLabel = "Bản dịch",
            TranslateEndpointLabel = "Điểm cuối HTTPS (tùy chọn, OpenAI / tùy chỉnh):",
            TranslateApiKeyLabel = "Khóa API (tùy chọn, Bearer token):",

            PinMenuOcr = "Trích xuất chữ (OCR)",
            PinMenuTranslate = "Dịch văn bản",
            PinMenuCopy = "Sao chép ảnh (Ctrl+C)",
            PinMenuSaveAs = "Lưu thành… (Ctrl+S)",
            PinMenuDragPng = "Kéo tệp PNG sang ứng dụng khác (Shift+Kéo)",
            PinMenuRotate = "Xoay phải 90°",
            PinMenuFlip = "Lật ngang",
            PinMenuReAnnotate = "Chú thích lại",
            PinMenuQrShare = "Chia sẻ QR nội mạng",
            PinMenuOpacityFormat = "Độ rõ {0}%",
            PinMenuCollapse = "Thu gọn / Mở rộng (Nhấp đúp)",
            PinMenuClose = "Đóng ảnh ghim (Esc)",
            PinCollapsedLabel = "GHIM",
            HistoryTitle = "Lịch sử ảnh chụp & GIF — MyCursorPet",
            HistoryOpenFolderBtn = "Mở thư mục lưu",
            HistoryRefreshBtn = "Làm mới",
            HistoryEmptyFormat = "Chụp màn hình bằng {0} để hiển thị ảnh tại đây.",
            HistoryPinBtn = "Ghim",
            HistoryCopyBtn = "Chép",
            HistoryEditBtn = "Sửa",
            HistoryDeleteConfirm = "Xóa vĩnh viễn ảnh chụp này?\n{0}"
        },

        // 1: English (en)
        new SnipUiStrings
        {
            FontFamily = "Segoe UI",
            SizeDimFormat = "{0} × {1} px",
            CopiedToast = "Copied to Clipboard",
            CopiedShort = "Copied",
            SavedToast = "Capture saved",
            PinnedToast = "Pinned to screen",
            SaveErrorMsg = "Unable to save image. Check disk space and folder write permissions, then retry.",
            LoupeHint = "C: Copy HEX · Wheel: Switch window region",

            TipPetIncludeOn = "Include pet in capture: On — Click to turn off",
            TipPetIncludeOff = "Include pet in capture: Off — Click to turn on",
            TipGroupShape = "Shapes",
            TipGroupArrow = "Arrow",
            TipGroupPen = "Pen",
            TipGroupPrivacy = "Blur & Redact",
            TipGroupStep = "Step Number",
            TipGroupText = "Text",

            TipShapeRect = "Rectangle",
            TipShapeRoundRect = "Rounded Rectangle",
            TipShapeEllipse = "Ellipse / Circle",
            TipShapeLine = "Straight Line",
            TipArrowStraight = "Straight Arrow",
            TipArrowCurved = "Curved Arrow",
            TipPenFreehand = "Solid Pen",
            TipPenHighlighter = "Highlighter",
            TipPrivacyBrushMosaic = "Mosaic Brush",
            TipPrivacyRectMosaic = "Mosaic Area",
            TipPrivacyRectBlur = "Gaussian Blur Area",
            TipPrivacyRectBlackout = "Solid Redact Area",
            TipStepReset = "Reset step number to 1",
            TipTextOutlined = "Outlined Text",
            TipTextCard = "Text on Card",
            TipSizeSmall = "Small",
            TipSizeMedium = "Medium",
            TipSizeLarge = "Large",

            TipActionOcr = "Extract Text (OCR)",
            TipActionTranslate = "Translate Text",
            TipActionScroll = "Scrolling Capture",
            TipActionGif = "Record GIF",
            TipActionUndo = "Undo",
            TipActionRedo = "Redo",
            TipActionSave = "Save (Shift+Click: Save As)",
            TipActionPin = "Pin to Screen",
            TipActionQr = "LAN QR Share",
            TipActionCancel = "Cancel",
            TipActionConfirm = "Confirm & Copy",

            ScrollTitle = "Scrolling Capture",
            ScrollAutoHint = "Auto-scrolling in progress. Press Enter to finish.",
            ScrollManualHint = "Manual scroll mode: roll the mouse wheel inside the frame to append.",
            ScrollDoneBtn = "Finish",
            ScrollCancelBtn = "Cancel",
            ScrollProgressFormat = "{0} frames · {1} × {2} px",
            ScrollLimitReached = "Maximum scrolling capture height reached.",
            ScrollErrorMsg = "Unable to capture the selected area. Close this window and retry.",

            OcrPanelTitle = "Text Recognition (OCR)",
            OcrScanning = "Recognizing text…",
            OcrNoTextFound = "No text detected in the selected area.",
            OcrLangAuto = "Auto",
            OcrLangVietnamese = "Tiếng Việt",
            OcrLangChinese = "中文",
            OcrLangEnglish = "English",
            OcrCopyAllBtn = "Copy All",
            OcrCopySelectionBtn = "Copy Selection",
            OcrPinNoteBtn = "Pin Note",
            OcrTranslateBtn = "Translate",
            OcrCloseBtn = "Close",
            OcrHoldOriginalBtn = "Hold to view original",
            OcrTier1Badge = "Windows OCR (Tier 1)",
            OcrTier2Badge = "Offline Neural OCR (Tier 2)",
            OcrTier1ChipShort = "Windows OCR",
            OcrTier2ChipShort = "Neural OCR T2",
            OcrTier2PromptVi = "Windows OCR lacks Vietnamese diacritics. Place the optional Tier 2 OCR pack in the OCR folder and click \"Rescan Pack\".",
            OcrOpenFolderBtn = "Open OCR Folder",
            OcrRescanBtn = "Rescan Pack",
            OcrPackReadyFormat = "Active engine: {0}",
            OcrPackMissingFormat = "Tier 2 OCR pack not installed. Place files in: {0}",
            OcrPackCorruptFormat = "Invalid OCR pack: {0}. Verify files and click \"Rescan Pack\".",
            OcrPackGuideBody = "Place the offline OCR companion files into the \"ocr\" folder next to MyCursorPet.exe (portable) or into %LocalAppData%\\MyCursorPet\\ocr\\, then click \"Rescan Pack\" to enable immediately.",
            OcrGuideHeaderFolders = "Folder lookup order (MyCursorPet.exe stays ~2 MB):",
            OcrGuideHeaderOnnx = "Layout A — ONNX Neural Pipeline (Recommended, 134/134 Vietnamese + CJK):",
            OcrGuideHeaderTess = "Layout B — Tesseract 5 Native (Fallback):",
            OcrGuideHeaderIntegrity = "Integrity warning:",
            OcrGuideHeaderMissing = "Missing files in scanned folder:",

            TranslateConfirmTitle = "Confirm Text Translation",
            TranslateConfirmBody = "Translate sends extracted text only (never the screenshot image) to an online translation service. Click \"Allow & Translate\" to proceed.",
            TranslateAllowBtn = "Allow & Translate",
            TranslateCancelBtn = "Cancel",
            TranslateInProgress = "Translating text…",
            TranslateErrorPrefix = "Translation failed: ",
            TranslateOriginalLabel = "Original",
            TranslateResultLabel = "Translation",
            TranslateEndpointLabel = "HTTPS Endpoint (optional, OpenAI / custom):",
            TranslateApiKeyLabel = "API Key (optional, Bearer token):",

            PinMenuOcr = "Extract Text (OCR)",
            PinMenuTranslate = "Translate Text",
            PinMenuCopy = "Copy Image (Ctrl+C)",
            PinMenuSaveAs = "Save As… (Ctrl+S)",
            PinMenuDragPng = "Drag PNG to another app (Shift+Drag)",
            PinMenuRotate = "Rotate 90° CW",
            PinMenuFlip = "Flip Horizontal",
            PinMenuReAnnotate = "Re-Annotate",
            PinMenuQrShare = "LAN QR Share",
            PinMenuOpacityFormat = "Opacity {0}%",
            PinMenuCollapse = "Collapse / Expand (Double-click)",
            PinMenuClose = "Close Pin (Esc)",
            PinCollapsedLabel = "PIN",
            HistoryTitle = "Capture History — MyCursorPet",
            HistoryOpenFolderBtn = "Open Folder",
            HistoryRefreshBtn = "Refresh",
            HistoryEmptyFormat = "Take a screenshot with {0} to show it here.",
            HistoryPinBtn = "Pin",
            HistoryCopyBtn = "Copy",
            HistoryEditBtn = "Edit",
            HistoryDeleteConfirm = "Permanently delete this capture?\n{0}"
        },

        // 2: Simplified Chinese (zh-CN)
        new SnipUiStrings
        {
            FontFamily = "Microsoft YaHei UI",
            SizeDimFormat = "{0} × {1} px",
            CopiedToast = "已复制到剪贴板",
            CopiedShort = "已复制",
            SavedToast = "截图已保存",
            PinnedToast = "已贴图置顶",
            SaveErrorMsg = "无法保存图片。请检查磁盘空间与目录写入权限后重试。",
            LoupeHint = "C: 复制色值 · 滚轮: 切换窗口区域",

            TipPetIncludeOn = "截图包含宠物：已开启 — 点击关闭",
            TipPetIncludeOff = "截图包含宠物：已关闭 — 点击开启",
            TipGroupShape = "图形",
            TipGroupArrow = "箭头",
            TipGroupPen = "画笔",
            TipGroupPrivacy = "马赛克与模糊",
            TipGroupStep = "序号标注",
            TipGroupText = "文字",

            TipShapeRect = "矩形",
            TipShapeRoundRect = "圆角矩形",
            TipShapeEllipse = "椭圆 / 正圆",
            TipShapeLine = "直线",
            TipArrowStraight = "直线箭头",
            TipArrowCurved = "曲线箭头",
            TipPenFreehand = "实线画笔",
            TipPenHighlighter = "荧光笔",
            TipPrivacyBrushMosaic = "马赛克画笔",
            TipPrivacyRectMosaic = "区域马赛克",
            TipPrivacyRectBlur = "高斯模糊",
            TipPrivacyRectBlackout = "纯黑遮挡",
            TipStepReset = "重置序号为 1",
            TipTextOutlined = "描边文字",
            TipTextCard = "卡片背景文字",
            TipSizeSmall = "小号",
            TipSizeMedium = "中号",
            TipSizeLarge = "大号",

            TipActionOcr = "提取文字 (OCR)",
            TipActionTranslate = "翻译文字",
            TipActionScroll = "长截图（滚动截屏）",
            TipActionGif = "录制 GIF",
            TipActionUndo = "撤销",
            TipActionRedo = "重做",
            TipActionSave = "保存（Shift+点击：另存为）",
            TipActionPin = "贴图置顶",
            TipActionQr = "局域网二维码分享",
            TipActionCancel = "取消",
            TipActionConfirm = "完成并复制",

            ScrollTitle = "滚动长截图",
            ScrollAutoHint = "正在自动滚动拼接。按 Enter 结束并保存。",
            ScrollManualHint = "手动滚动模式：在框内滚动鼠标滚轮继续拼接。",
            ScrollDoneBtn = "完成",
            ScrollCancelBtn = "取消",
            ScrollProgressFormat = "{0} 帧 · {1} × {2} px",
            ScrollLimitReached = "已达到长截图最大高度上限。",
            ScrollErrorMsg = "无法捕获所选区域。关闭此窗口后重试。",

            OcrPanelTitle = "文字识别 (OCR)",
            OcrScanning = "正在识别文字…",
            OcrNoTextFound = "所选区域未检测到文字。",
            OcrLangAuto = "自动",
            OcrLangVietnamese = "Tiếng Việt",
            OcrLangChinese = "中文",
            OcrLangEnglish = "English",
            OcrCopyAllBtn = "复制全部",
            OcrCopySelectionBtn = "复制选中",
            OcrPinNoteBtn = "贴为便签",
            OcrTranslateBtn = "翻译",
            OcrCloseBtn = "关闭",
            OcrHoldOriginalBtn = "按住查看原图",
            OcrTier1Badge = "Windows OCR（基础层）",
            OcrTier2Badge = "离线神经 OCR（增强层）",
            OcrTier1ChipShort = "Windows OCR",
            OcrTier2ChipShort = "神经 OCR T2",
            OcrTier2PromptVi = "Windows OCR 不支持越南语完整声调。将增强 OCR 文件放入 OCR 目录后点击“重新扫描”。",
            OcrOpenFolderBtn = "打开 OCR 目录",
            OcrRescanBtn = "重新扫描",
            OcrPackReadyFormat = "当前引擎：{0}",
            OcrPackMissingFormat = "未安装增强 OCR 包。请将文件放入：{0}",
            OcrPackCorruptFormat = "OCR 扩展包异常：{0}。核对文件后点击“重新扫描”。",
            OcrPackGuideBody = "将离线 OCR 扩展文件放入 MyCursorPet.exe 同级目录的 \"ocr\" 文件夹（便携模式）或 %LocalAppData%\\MyCursorPet\\ocr\\，随后点击“重新扫描”立即生效。",
            OcrGuideHeaderFolders = "目录查找顺序（MyCursorPet.exe 保持约 2 MB）：",
            OcrGuideHeaderOnnx = "方案 A — ONNX 神经管道（推荐，完整越南语 + 中英文）：",
            OcrGuideHeaderTess = "方案 B — Tesseract 5 原生（备用）：",
            OcrGuideHeaderIntegrity = "完整性警告：",
            OcrGuideHeaderMissing = "当前目录缺失文件：",

            TranslateConfirmTitle = "确认在线翻译",
            TranslateConfirmBody = "翻译功能仅发送已提取的文字（不上传截图图片）至在线翻译服务。点击“允许并翻译”继续。",
            TranslateAllowBtn = "允许并翻译",
            TranslateCancelBtn = "取消",
            TranslateInProgress = "正在翻译…",
            TranslateErrorPrefix = "翻译失败：",
            TranslateOriginalLabel = "原文",
            TranslateResultLabel = "译文",
            TranslateEndpointLabel = "HTTPS 端点（可选，OpenAI / 自定义）：",
            TranslateApiKeyLabel = "API 密钥（可选，Bearer 令牌）：",

            PinMenuOcr = "提取文字 (OCR)",
            PinMenuTranslate = "翻译文字",
            PinMenuCopy = "复制图片 (Ctrl+C)",
            PinMenuSaveAs = "另存为… (Ctrl+S)",
            PinMenuDragPng = "拖出 PNG 文件 (Shift+拖动)",
            PinMenuRotate = "顺时针旋转 90°",
            PinMenuFlip = "水平翻转",
            PinMenuReAnnotate = "重新标注",
            PinMenuQrShare = "局域网二维码分享",
            PinMenuOpacityFormat = "不透明度 {0}%",
            PinMenuCollapse = "收起 / 展开（双击）",
            PinMenuClose = "关闭贴图 (Esc)",
            PinCollapsedLabel = "贴图",
            HistoryTitle = "截图与 GIF 历史 — MyCursorPet",
            HistoryOpenFolderBtn = "打开保存目录",
            HistoryRefreshBtn = "刷新",
            HistoryEmptyFormat = "按 {0} 截屏后将在此处显示。",
            HistoryPinBtn = "贴图",
            HistoryCopyBtn = "复制",
            HistoryEditBtn = "编辑",
            HistoryDeleteConfirm = "永久删除这张截图？\n{0}"
        },

        // 3: Traditional Chinese (zh-TW) — strictly Traditional characters only
        new SnipUiStrings
        {
            FontFamily = "Microsoft YaHei UI",
            SizeDimFormat = "{0} × {1} px",
            CopiedToast = "已複製到剪貼簿",
            CopiedShort = "已複製",
            SavedToast = "截圖已儲存",
            PinnedToast = "已釘選置頂",
            SaveErrorMsg = "無法儲存圖片。請檢查磁碟空間與目錄寫入權限後重試。",
            LoupeHint = "C: 複製色碼 · 滾輪: 切換視窗區域",

            TipPetIncludeOn = "截圖包含寵物：已開啟 — 點擊關閉",
            TipPetIncludeOff = "截圖包含寵物：已關閉 — 點擊開啟",
            TipGroupShape = "圖形",
            TipGroupArrow = "箭頭",
            TipGroupPen = "畫筆",
            TipGroupPrivacy = "馬賽克與模糊",
            TipGroupStep = "步驟編號",
            TipGroupText = "文字",

            TipShapeRect = "矩形",
            TipShapeRoundRect = "圓角矩形",
            TipShapeEllipse = "橢圓 / 正圓",
            TipShapeLine = "直線",
            TipArrowStraight = "直線箭頭",
            TipArrowCurved = "曲線箭頭",
            TipPenFreehand = "實線畫筆",
            TipPenHighlighter = "螢光筆",
            TipPrivacyBrushMosaic = "馬賽克畫筆",
            TipPrivacyRectMosaic = "區域馬賽克",
            TipPrivacyRectBlur = "高斯模糊",
            TipPrivacyRectBlackout = "純黑遮擋",
            TipStepReset = "重設編號為 1",
            TipTextOutlined = "描邊文字",
            TipTextCard = "卡片背景文字",
            TipSizeSmall = "小號",
            TipSizeMedium = "中號",
            TipSizeLarge = "大號",

            TipActionOcr = "擷取文字 (OCR)",
            TipActionTranslate = "翻譯文字",
            TipActionScroll = "捲動長截圖",
            TipActionGif = "錄製 GIF",
            TipActionUndo = "復原",
            TipActionRedo = "重做",
            TipActionSave = "儲存（Shift+點擊：另存新檔）",
            TipActionPin = "釘選置頂",
            TipActionQr = "區網 QR 分享",
            TipActionCancel = "取消",
            TipActionConfirm = "完成並複製",

            ScrollTitle = "捲動長截圖",
            ScrollAutoHint = "正在自動捲動拼接。按 Enter 結束並儲存。",
            ScrollManualHint = "手動捲動模式：在框內捲動滑鼠滾輪繼續拼接。",
            ScrollDoneBtn = "完成",
            ScrollCancelBtn = "取消",
            ScrollProgressFormat = "{0} 幀 · {1} × {2} px",
            ScrollLimitReached = "已達長截圖最大高度上限。",
            ScrollErrorMsg = "無法擷取所選區域。關閉此視窗後重試。",

            OcrPanelTitle = "文字辨識 (OCR)",
            OcrScanning = "正在辨識文字…",
            OcrNoTextFound = "所選區域未偵測到文字。",
            OcrLangAuto = "自動",
            OcrLangVietnamese = "Tiếng Việt",
            OcrLangChinese = "中文",
            OcrLangEnglish = "English",
            OcrCopyAllBtn = "複製全部",
            OcrCopySelectionBtn = "複製選取",
            OcrPinNoteBtn = "釘為便籤",
            OcrTranslateBtn = "翻譯",
            OcrCloseBtn = "關閉",
            OcrHoldOriginalBtn = "長按檢視原圖",
            OcrTier1Badge = "Windows OCR（基礎層）",
            OcrTier2Badge = "離線神經 OCR（增強層）",
            OcrTier1ChipShort = "Windows OCR",
            OcrTier2ChipShort = "神經 OCR T2",
            OcrTier2PromptVi = "Windows OCR 不支援越南語完整聲調。將增強 OCR 檔案放入 OCR 資料夾後點擊「重新掃描」。",
            OcrOpenFolderBtn = "開啟 OCR 資料夾",
            OcrRescanBtn = "重新掃描",
            OcrPackReadyFormat = "目前引擎：{0}",
            OcrPackMissingFormat = "尚未安裝增強 OCR 套件。請將檔案放入：{0}",
            OcrPackCorruptFormat = "OCR 套件無效：{0}。確認檔案後點擊「重新掃描」。",
            OcrPackGuideBody = "將離線 OCR 擴充檔案放入 MyCursorPet.exe 同層的 \"ocr\" 資料夾（可攜模式）或 %LocalAppData%\\MyCursorPet\\ocr\\，再點擊「重新掃描」立即啟用。",
            OcrGuideHeaderFolders = "資料夾搜尋順序（MyCursorPet.exe 維持約 2 MB）：",
            OcrGuideHeaderOnnx = "方案 A — ONNX 神經管線（推薦，完整越南語 + 中英文）：",
            OcrGuideHeaderTess = "方案 B — Tesseract 5 原生（備用）：",
            OcrGuideHeaderIntegrity = "完整性警告：",
            OcrGuideHeaderMissing = "目前資料夾缺失檔案：",

            TranslateConfirmTitle = "確認線上翻譯",
            TranslateConfirmBody = "翻譯功能僅傳送已擷取的文字（不傳送截圖圖片）至線上翻譯服務。點擊「允許並翻譯」繼續。",
            TranslateAllowBtn = "允許並翻譯",
            TranslateCancelBtn = "取消",
            TranslateInProgress = "正在翻譯…",
            TranslateErrorPrefix = "翻譯失敗：",
            TranslateOriginalLabel = "原文",
            TranslateResultLabel = "譯文",
            TranslateEndpointLabel = "HTTPS 端點（選填，OpenAI / 自訂）：",
            TranslateApiKeyLabel = "API 金鑰（選填，Bearer 權杖）：",

            PinMenuOcr = "擷取文字 (OCR)",
            PinMenuTranslate = "翻譯文字",
            PinMenuCopy = "複製圖片 (Ctrl+C)",
            PinMenuSaveAs = "另存新檔… (Ctrl+S)",
            PinMenuDragPng = "拖出 PNG 檔案 (Shift+拖曳)",
            PinMenuRotate = "順時針旋轉 90°",
            PinMenuFlip = "水平翻轉",
            PinMenuReAnnotate = "重新標註",
            PinMenuQrShare = "區網 QR 分享",
            PinMenuOpacityFormat = "不透明度 {0}%",
            PinMenuCollapse = "收合 / 展開（雙擊）",
            PinMenuClose = "關閉釘選 (Esc)",
            PinCollapsedLabel = "釘選",
            HistoryTitle = "截圖與 GIF 紀錄 — MyCursorPet",
            HistoryOpenFolderBtn = "開啟儲存資料夾",
            HistoryRefreshBtn = "重新整理",
            HistoryEmptyFormat = "按 {0} 截圖後將在此顯示。",
            HistoryPinBtn = "釘選",
            HistoryCopyBtn = "複製",
            HistoryEditBtn = "編輯",
            HistoryDeleteConfirm = "永久刪除這張截圖？\n{0}"
        },

        // 4: Japanese (ja)
        new SnipUiStrings
        {
            FontFamily = "Meiryo UI",
            SizeDimFormat = "{0} × {1} px",
            CopiedToast = "クリップボードにコピーしました",
            CopiedShort = "コピー済",
            SavedToast = "画像を保存しました",
            PinnedToast = "画面にピン留めしました",
            SaveErrorMsg = "画像を保存できません。空き容量とフォルダの書き込み権限を確認し、再試行してください。",
            LoupeHint = "C: HEXコピー · ホイール: ウィンドウ切替",

            TipPetIncludeOn = "ペットを含めて撮影：オン — クリックでオフ",
            TipPetIncludeOff = "ペットを含めて撮影：オフ — クリックでオン",
            TipGroupShape = "図形",
            TipGroupArrow = "矢印",
            TipGroupPen = "ペン",
            TipGroupPrivacy = "モザイク・ぼかし",
            TipGroupStep = "番号ステップ",
            TipGroupText = "テキスト",

            TipShapeRect = "四角形",
            TipShapeRoundRect = "角丸四角形",
            TipShapeEllipse = "楕円 / 正円",
            TipShapeLine = "直線",
            TipArrowStraight = "直線矢印",
            TipArrowCurved = "曲線矢印",
            TipPenFreehand = "ペン",
            TipPenHighlighter = "マーカー",
            TipPrivacyBrushMosaic = "モザイクブラシ",
            TipPrivacyRectMosaic = "範囲モザイク",
            TipPrivacyRectBlur = "ガウスぼかし",
            TipPrivacyRectBlackout = "黒塗りマスク",
            TipStepReset = "番号を 1 に戻す",
            TipTextOutlined = "縁取りテキスト",
            TipTextCard = "背景カード付きテキスト",
            TipSizeSmall = "小",
            TipSizeMedium = "中",
            TipSizeLarge = "大",

            TipActionOcr = "文字抽出 (OCR)",
            TipActionTranslate = "テキスト翻訳",
            TipActionScroll = "スクロール撮影",
            TipActionGif = "GIF 録画",
            TipActionUndo = "元に戻す",
            TipActionRedo = "やり直し",
            TipActionSave = "保存（Shift+クリック：名前を付けて保存）",
            TipActionPin = "画面にピン留め",
            TipActionQr = "LAN QR 共有",
            TipActionCancel = "キャンセル",
            TipActionConfirm = "確定してコピー",

            ScrollTitle = "スクロール撮影",
            ScrollAutoHint = "自動スクロール中です。Enter キーで完了します。",
            ScrollManualHint = "手動スクロールモード：枠内でホイールを回して連結します。",
            ScrollDoneBtn = "完了",
            ScrollCancelBtn = "キャンセル",
            ScrollProgressFormat = "{0} 枚 · {1} × {2} px",
            ScrollLimitReached = "スクロール撮影の最大高さに達しました。",
            ScrollErrorMsg = "選択領域を撮影できません。このウィンドウを閉じて再試行してください。",

            OcrPanelTitle = "文字認識 (OCR)",
            OcrScanning = "文字を認識しています…",
            OcrNoTextFound = "選択領域に文字が見つかりませんでした。",
            OcrLangAuto = "自動",
            OcrLangVietnamese = "Tiếng Việt",
            OcrLangChinese = "中文",
            OcrLangEnglish = "English",
            OcrCopyAllBtn = "すべてコピー",
            OcrCopySelectionBtn = "選択部分をコピー",
            OcrPinNoteBtn = "付箋に固定",
            OcrTranslateBtn = "翻訳",
            OcrCloseBtn = "閉じる",
            OcrHoldOriginalBtn = "長押しで元画像を表示",
            OcrTier1Badge = "Windows OCR (標準)",
            OcrTier2Badge = "オフライン Neural OCR (拡張)",
            OcrTier1ChipShort = "Windows OCR",
            OcrTier2ChipShort = "Neural OCR T2",
            OcrTier2PromptVi = "Windows OCR はベトナム語の声調記号に対応していません。拡張 OCR パックを配置して「再スキャン」を押してください。",
            OcrOpenFolderBtn = "OCR フォルダを開く",
            OcrRescanBtn = "再スキャン",
            OcrPackReadyFormat = "稼働エンジン：{0}",
            OcrPackMissingFormat = "拡張 OCR パック未導入。配置先：{0}",
            OcrPackCorruptFormat = "OCR パックが無効です：{0}。ファイルを確認して「再スキャン」を押してください。",
            OcrPackGuideBody = "オフライン OCR 拡張ファイルを MyCursorPet.exe と同じ場所の \"ocr\" フォルダ、または %LocalAppData%\\MyCursorPet\\ocr\\ に配置し、「再スキャン」で即時有効化します。",
            OcrGuideHeaderFolders = "フォルダ検索順（MyCursorPet.exe 本体は約 2 MB を維持）:",
            OcrGuideHeaderOnnx = "方式 A — ONNX Neural パイプライン（推奨、ベトナム語完全対応 + 日中英）:",
            OcrGuideHeaderTess = "方式 B — Tesseract 5 ネイティブ（予備）:",
            OcrGuideHeaderIntegrity = "整合性の警告:",
            OcrGuideHeaderMissing = "不足しているファイル:",

            TranslateConfirmTitle = "オンライン翻訳の確認",
            TranslateConfirmBody = "翻訳機能は抽出されたテキストのみ（画像は送信しません）をオンライン翻訳サービスへ送信します。「許可して翻訳」を押して続行します。",
            TranslateAllowBtn = "許可して翻訳",
            TranslateCancelBtn = "キャンセル",
            TranslateInProgress = "翻訳しています…",
            TranslateErrorPrefix = "翻訳エラー：",
            TranslateOriginalLabel = "原文",
            TranslateResultLabel = "訳文",
            TranslateEndpointLabel = "HTTPS エンドポイント（任意、OpenAI / カスタム）:",
            TranslateApiKeyLabel = "API キー（任意、Bearer トークン）:",

            PinMenuOcr = "文字抽出 (OCR)",
            PinMenuTranslate = "テキスト翻訳",
            PinMenuCopy = "画像をコピー (Ctrl+C)",
            PinMenuSaveAs = "名前を付けて保存… (Ctrl+S)",
            PinMenuDragPng = "PNG としてドラッグ (Shift+ドラッグ)",
            PinMenuRotate = "右に 90° 回転",
            PinMenuFlip = "左右反転",
            PinMenuReAnnotate = "再編集",
            PinMenuQrShare = "LAN QR 共有",
            PinMenuOpacityFormat = "不透明度 {0}%",
            PinMenuCollapse = "折りたたみ / 展開（ダブルクリック）",
            PinMenuClose = "ピンを閉じる (Esc)",
            PinCollapsedLabel = "ピン",
            HistoryTitle = "キャプチャ履歴 — MyCursorPet",
            HistoryOpenFolderBtn = "保存フォルダを開く",
            HistoryRefreshBtn = "更新",
            HistoryEmptyFormat = "{0} でスクリーンショットを撮るとここに表示されます。",
            HistoryPinBtn = "ピン",
            HistoryCopyBtn = "コピー",
            HistoryEditBtn = "編集",
            HistoryDeleteConfirm = "このキャプチャを完全に削除しますか？\n{0}"
        },

        // 5: Korean (ko)
        new SnipUiStrings
        {
            FontFamily = "Malgun Gothic",
            SizeDimFormat = "{0} × {1} px",
            CopiedToast = "클립보드에 복사됨",
            CopiedShort = "복사됨",
            SavedToast = "캡처 저장됨",
            PinnedToast = "화면에 고정됨",
            SaveErrorMsg = "이미지를 저장할 수 없습니다. 디스크 여유 공간과 폴더 쓰기 권한을 확인한 뒤 다시 시도하세요.",
            LoupeHint = "C: HEX 복사 · 휠: 창 영역 전환",

            TipPetIncludeOn = "캡처에 펫 포함: 켜짐 — 클릭하여 끄기",
            TipPetIncludeOff = "캡처에 펫 포함: 꺼짐 — 클릭하여 켜기",
            TipGroupShape = "도형",
            TipGroupArrow = "화살표",
            TipGroupPen = "펜",
            TipGroupPrivacy = "모자이크 및 흐림",
            TipGroupStep = "단계 번호",
            TipGroupText = "텍스트",

            TipShapeRect = "사각형",
            TipShapeRoundRect = "둥근 사각형",
            TipShapeEllipse = "타원 / 원",
            TipShapeLine = "직선",
            TipArrowStraight = "직선 화살표",
            TipArrowCurved = "곡선 화살표",
            TipPenFreehand = "실선 펜",
            TipPenHighlighter = "형광펜",
            TipPrivacyBrushMosaic = "모자이크 브러시",
            TipPrivacyRectMosaic = "영역 모자이크",
            TipPrivacyRectBlur = "가우시안 흐림",
            TipPrivacyRectBlackout = "검정 가림막",
            TipStepReset = "단계 번호를 1로 초기화",
            TipTextOutlined = "외곽선 텍스트",
            TipTextCard = "카드 배경 텍스트",
            TipSizeSmall = "작게",
            TipSizeMedium = "보통",
            TipSizeLarge = "크게",

            TipActionOcr = "텍스트 추출 (OCR)",
            TipActionTranslate = "텍스트 번역",
            TipActionScroll = "스크롤 캡처",
            TipActionGif = "GIF 녹화",
            TipActionUndo = "실행 취소",
            TipActionRedo = "다시 실행",
            TipActionSave = "저장 (Shift+클릭: 다른 이름으로 저장)",
            TipActionPin = "화면에 고정",
            TipActionQr = "LAN QR 공유",
            TipActionCancel = "취소",
            TipActionConfirm = "확인 및 복사",

            ScrollTitle = "스크롤 캡처",
            ScrollAutoHint = "자동 스크롤 진행 중입니다. Enter 키를 눌러 완료하세요.",
            ScrollManualHint = "수동 스크롤 모드: 프레임 안에서 마우스 휠을 굴려 이어 붙이세요.",
            ScrollDoneBtn = "완료",
            ScrollCancelBtn = "취소",
            ScrollProgressFormat = "{0}프레임 · {1} × {2} px",
            ScrollLimitReached = "스크롤 캡처 최대 높이에 도달했습니다.",
            ScrollErrorMsg = "선택 영역을 캡처할 수 없습니다. 창을 닫고 다시 시도하세요.",

            OcrPanelTitle = "텍스트 인식 (OCR)",
            OcrScanning = "텍스트를 인식하는 중…",
            OcrNoTextFound = "선택 영역에서 텍스트를 찾지 못했습니다.",
            OcrLangAuto = "자동",
            OcrLangVietnamese = "Tiếng Việt",
            OcrLangChinese = "中文",
            OcrLangEnglish = "English",
            OcrCopyAllBtn = "전체 복사",
            OcrCopySelectionBtn = "선택 복사",
            OcrPinNoteBtn = "메모로 고정",
            OcrTranslateBtn = "번역",
            OcrCloseBtn = "닫기",
            OcrHoldOriginalBtn = "길게 눌러 원본 보기",
            OcrTier1Badge = "Windows OCR (기본)",
            OcrTier2Badge = "오프라인 신경망 OCR (확장)",
            OcrTier1ChipShort = "Windows OCR",
            OcrTier2ChipShort = "신경망 OCR T2",
            OcrTier2PromptVi = "Windows OCR은 베트남어 성조를 지원하지 않습니다. 확장 OCR 팩 파일을 OCR 폴더에 넣은 뒤 \"다시 스캔\"을 누르세요.",
            OcrOpenFolderBtn = "OCR 폴더 열기",
            OcrRescanBtn = "다시 스캔",
            OcrPackReadyFormat = "사용 중인 엔진: {0}",
            OcrPackMissingFormat = "확장 OCR 팩이 없습니다. 파일 위치: {0}",
            OcrPackCorruptFormat = "OCR 팩 오류: {0}. 파일을 확인한 뒤 \"다시 스캔\"을 누르세요.",
            OcrPackGuideBody = "오프라인 OCR 확장 파일을 MyCursorPet.exe 옆의 \"ocr\" 폴더(포터블) 또는 %LocalAppData%\\MyCursorPet\\ocr\\에 넣은 뒤 \"다시 스캔\"을 누르면 즉시 적용됩니다.",
            OcrGuideHeaderFolders = "폴더 검색 순서 (MyCursorPet.exe ~2 MB 유지):",
            OcrGuideHeaderOnnx = "방식 A — ONNX 신경망 파이프라인 (권장, 베트남어 성조 + 한중영):",
            OcrGuideHeaderTess = "방식 B — Tesseract 5 네이티브 (대체):",
            OcrGuideHeaderIntegrity = "무결성 경고:",
            OcrGuideHeaderMissing = "누락된 파일:",

            TranslateConfirmTitle = "온라인 번역 확인",
            TranslateConfirmBody = "번역 기능은 추출된 텍스트만(이미지는 전송하지 않음) 온라인 번역 서비스로 전송합니다. 계속하려면 \"허용 및 번역\"을 누르세요.",
            TranslateAllowBtn = "허용 및 번역",
            TranslateCancelBtn = "취소",
            TranslateInProgress = "번역하는 중…",
            TranslateErrorPrefix = "번역 실패: ",
            TranslateOriginalLabel = "원문",
            TranslateResultLabel = "번역문",
            TranslateEndpointLabel = "HTTPS 엔드포인트 (선택, OpenAI / 사용자 지정):",
            TranslateApiKeyLabel = "API 키 (선택, Bearer 토큰):",

            PinMenuOcr = "텍스트 추출 (OCR)",
            PinMenuTranslate = "텍스트 번역",
            PinMenuCopy = "이미지 복사 (Ctrl+C)",
            PinMenuSaveAs = "다른 이름으로 저장… (Ctrl+S)",
            PinMenuDragPng = "다른 앱으로 PNG 드래그 (Shift+드래그)",
            PinMenuRotate = "시계 방향 90° 회전",
            PinMenuFlip = "좌우 반전",
            PinMenuReAnnotate = "다시 주석 달기",
            PinMenuQrShare = "LAN QR 공유",
            PinMenuOpacityFormat = "투명도 {0}%",
            PinMenuCollapse = "접기 / 펼치기 (더블클릭)",
            PinMenuClose = "고정 창 닫기 (Esc)",
            PinCollapsedLabel = "고정",
            HistoryTitle = "캡처 기록 — MyCursorPet",
            HistoryOpenFolderBtn = "저장 폴더 열기",
            HistoryRefreshBtn = "새로 고침",
            HistoryEmptyFormat = "{0} 키로 화면을 캡처하면 여기에 표시됩니다.",
            HistoryPinBtn = "고정",
            HistoryCopyBtn = "복사",
            HistoryEditBtn = "편집",
            HistoryDeleteConfirm = "이 캡처를 영구적으로 삭제하시겠습니까?\n{0}"
        }
    };

    public static int Count { get { return Table.Length + ExtendedTable.Length; } }

    public static SnipUiStrings ForLang(int langId)
    {
        if (langId >= 0 && langId < Table.Length) return Table[langId];
        int ext = langId - Table.Length;
        if (ext >= 0 && ext < ExtendedTable.Length) return ExtendedTable[ext];
        return Table[0];
    }

    public static void VerifyAll()
    {
        if (Count != 20)
            throw new InvalidOperationException("SnipUiStrings.Count mismatch: expected 20, got " + Count);
        for (int i = 0; i < Count; i++)
        {
            SnipUiStrings s = ForLang(i);
            string[] required =
            {
                s.FontFamily, s.SizeDimFormat, s.CopiedToast, s.CopiedShort, s.SavedToast, s.PinnedToast, s.SaveErrorMsg, s.LoupeHint,
                s.TipPetIncludeOn, s.TipPetIncludeOff, s.TipGroupShape, s.TipGroupArrow, s.TipGroupPen, s.TipGroupPrivacy, s.TipGroupStep, s.TipGroupText,
                s.TipShapeRect, s.TipShapeRoundRect, s.TipShapeEllipse, s.TipShapeLine, s.TipArrowStraight, s.TipArrowCurved,
                s.TipPenFreehand, s.TipPenHighlighter, s.TipPrivacyBrushMosaic, s.TipPrivacyRectMosaic, s.TipPrivacyRectBlur, s.TipPrivacyRectBlackout,
                s.TipStepReset, s.TipTextOutlined, s.TipTextCard, s.TipSizeSmall, s.TipSizeMedium, s.TipSizeLarge,
                s.TipActionOcr, s.TipActionTranslate, s.TipActionScroll, s.TipActionGif, s.TipActionUndo, s.TipActionRedo,
                s.TipActionSave, s.TipActionPin, s.TipActionQr, s.TipActionCancel, s.TipActionConfirm,
                s.ScrollTitle, s.ScrollAutoHint, s.ScrollManualHint, s.ScrollDoneBtn, s.ScrollCancelBtn, s.ScrollProgressFormat, s.ScrollLimitReached, s.ScrollErrorMsg,
                s.OcrPanelTitle, s.OcrScanning, s.OcrNoTextFound, s.OcrLangAuto, s.OcrLangVietnamese, s.OcrLangChinese, s.OcrLangEnglish,
                s.OcrCopyAllBtn, s.OcrCopySelectionBtn, s.OcrPinNoteBtn, s.OcrTranslateBtn, s.OcrCloseBtn, s.OcrHoldOriginalBtn,
                s.OcrTier1Badge, s.OcrTier2Badge, s.OcrTier1ChipShort, s.OcrTier2ChipShort, s.OcrTier2PromptVi, s.OcrOpenFolderBtn, s.OcrRescanBtn,
                s.OcrPackReadyFormat, s.OcrPackMissingFormat, s.OcrPackCorruptFormat, s.OcrPackGuideBody,
                s.OcrGuideHeaderFolders, s.OcrGuideHeaderOnnx, s.OcrGuideHeaderTess, s.OcrGuideHeaderIntegrity, s.OcrGuideHeaderMissing,
                s.TranslateConfirmTitle, s.TranslateConfirmBody, s.TranslateAllowBtn, s.TranslateCancelBtn,
                s.TranslateInProgress, s.TranslateErrorPrefix, s.TranslateOriginalLabel, s.TranslateResultLabel,
                s.TranslateEndpointLabel, s.TranslateApiKeyLabel,
                s.PinMenuOcr, s.PinMenuTranslate, s.PinMenuCopy, s.PinMenuSaveAs, s.PinMenuDragPng, s.PinMenuRotate,
                s.PinMenuFlip, s.PinMenuReAnnotate, s.PinMenuQrShare, s.PinMenuOpacityFormat, s.PinMenuCollapse, s.PinMenuClose,
                s.PinCollapsedLabel, s.HistoryTitle, s.HistoryOpenFolderBtn, s.HistoryRefreshBtn, s.HistoryEmptyFormat,
                s.HistoryPinBtn, s.HistoryCopyBtn, s.HistoryEditBtn, s.HistoryDeleteConfirm
            };
            for (int k = 0; k < required.Length; k++)
            {
                if (string.IsNullOrEmpty(required[k]))
                    throw new InvalidOperationException("Missing SnipUiStrings field #" + k + " for lang " + i);
            }
        }

        // Strict Traditional Chinese audit on zh-TW (index 3): Simplified-only characters strictly forbidden.
        SnipUiStrings tw = Table[3];
        string simplifiedForbidden = "红猫盘壳银绒动边细线无还触发开关击滚轮摇键转飞与闲启环让处标记样冲汇浆笋贝鹅呜嘤请组鱼风阳狮辉樱剑圣麦棱镜哗绽啸节"
            + "复图头笔荧马赛涂销认贴宠简语离设闭错将仅帧编辑签块宽圆骤检扫损径压权";
        string[] twFields =
        {
            tw.CopiedToast, tw.CopiedShort, tw.SavedToast, tw.PinnedToast, tw.SaveErrorMsg, tw.LoupeHint,
            tw.TipPetIncludeOn, tw.TipPetIncludeOff, tw.TipGroupShape, tw.TipGroupArrow, tw.TipGroupPen, tw.TipGroupPrivacy, tw.TipGroupStep, tw.TipGroupText,
            tw.TipShapeRect, tw.TipShapeRoundRect, tw.TipShapeEllipse, tw.TipShapeLine, tw.TipArrowStraight, tw.TipArrowCurved,
            tw.TipPenFreehand, tw.TipPenHighlighter, tw.TipPrivacyBrushMosaic, tw.TipPrivacyRectMosaic, tw.TipPrivacyRectBlur, tw.TipPrivacyRectBlackout,
            tw.TipStepReset, tw.TipTextOutlined, tw.TipTextCard, tw.TipSizeSmall, tw.TipSizeMedium, tw.TipSizeLarge,
            tw.TipActionOcr, tw.TipActionTranslate, tw.TipActionScroll, tw.TipActionGif, tw.TipActionUndo, tw.TipActionRedo,
            tw.TipActionSave, tw.TipActionPin, tw.TipActionQr, tw.TipActionCancel, tw.TipActionConfirm,
            tw.ScrollTitle, tw.ScrollAutoHint, tw.ScrollManualHint, tw.ScrollDoneBtn, tw.ScrollCancelBtn, tw.ScrollProgressFormat, tw.ScrollLimitReached, tw.ScrollErrorMsg,
            tw.OcrPanelTitle, tw.OcrScanning, tw.OcrNoTextFound, tw.OcrLangAuto,
            tw.OcrCopyAllBtn, tw.OcrCopySelectionBtn, tw.OcrPinNoteBtn, tw.OcrTranslateBtn, tw.OcrCloseBtn, tw.OcrHoldOriginalBtn,
            tw.OcrTier1Badge, tw.OcrTier2Badge, tw.OcrTier1ChipShort, tw.OcrTier2ChipShort, tw.OcrTier2PromptVi, tw.OcrOpenFolderBtn, tw.OcrRescanBtn,
            tw.OcrPackReadyFormat, tw.OcrPackMissingFormat, tw.OcrPackCorruptFormat, tw.OcrPackGuideBody,
            tw.OcrGuideHeaderFolders, tw.OcrGuideHeaderOnnx, tw.OcrGuideHeaderTess, tw.OcrGuideHeaderIntegrity, tw.OcrGuideHeaderMissing,
            tw.TranslateConfirmTitle, tw.TranslateConfirmBody, tw.TranslateAllowBtn, tw.TranslateCancelBtn,
            tw.TranslateInProgress, tw.TranslateErrorPrefix, tw.TranslateOriginalLabel, tw.TranslateResultLabel,
            tw.TranslateEndpointLabel, tw.TranslateApiKeyLabel,
            tw.PinMenuOcr, tw.PinMenuTranslate, tw.PinMenuCopy, tw.PinMenuSaveAs, tw.PinMenuDragPng, tw.PinMenuRotate,
            tw.PinMenuFlip, tw.PinMenuReAnnotate, tw.PinMenuQrShare, tw.PinMenuOpacityFormat, tw.PinMenuCollapse, tw.PinMenuClose,
            tw.PinCollapsedLabel, tw.HistoryTitle, tw.HistoryOpenFolderBtn, tw.HistoryRefreshBtn, tw.HistoryEmptyFormat,
            tw.HistoryPinBtn, tw.HistoryCopyBtn, tw.HistoryEditBtn, tw.HistoryDeleteConfirm
        };
        for (int f = 0; f < twFields.Length; f++)
        {
            string val = twFields[f];
            for (int c = 0; c < val.Length; c++)
            {
                if (simplifiedForbidden.IndexOf(val[c]) >= 0)
                    throw new InvalidOperationException("Simplified char '" + val[c] + "' leaked into zh-TW SnipUiStrings: " + val);
            }
        }
    }
}

public static class SnipContractsSelfTest
{
    public static void Run()
    {
        SnipUiStrings.VerifyAll();

        // Verify Light & Dark palette contrast ratios across all 3 studio themes
        for (int theme = 0; theme < 3; theme++)
        {
            SnipThemePalette light = SnipThemePalette.Create(false, theme);
            SnipThemePalette dark = SnipThemePalette.Create(true, theme);
            VerifyPaletteContrast(light, "Light/" + theme);
            VerifyPaletteContrast(dark, "Dark/" + theme);
        }

        // Verify state resolution & snapshot deep clone isolation
        var st = new SnipToolbarState { ActiveGroup = SnipPrimaryGroup.Privacy, PrivacyVar = SnipPrivacyVariant.BrushMosaic };
        if (st.ResolveActiveAnnotationKind() != SnipAnnotationKind.BrushMosaic)
            throw new InvalidOperationException("SnipToolbarState privacy variant resolution failed");

        var item = new SnipAnnotationItem
        {
            Id = 1,
            Kind = SnipAnnotationKind.CurvedArrow,
            Start = new PointF(10, 20),
            End = new PointF(110, 80),
            ControlPoint = new PointF(60, 10),
            HasCustomControlPoint = true,
            Points = new List<PointF> { new PointF(10, 20), new PointF(110, 80) }
        };
        var snap = new SnipUndoSnapshot { SelectionRect = new Rectangle(10, 10, 200, 100), NextStepNumber = 3 };
        snap.Items.Add(item);
        SnipUndoSnapshot copy = snap.Clone();
        item.Offset(50, 50);
        if (copy.Items[0].Start.X != 10f || copy.Items[0].ControlPoint.X != 60f)
            throw new InvalidOperationException("SnipUndoSnapshot deep clone mutated source");

        OcrPackStatus defPack = OcrPackStatus.CreateDefaultPaths();
        if (string.IsNullOrEmpty(defPack.PortableFolderPath) || string.IsNullOrEmpty(defPack.LocalAppDataFolderPath))
            throw new InvalidOperationException("OcrPackStatus default lookup paths empty");
    }

    static void VerifyPaletteContrast(SnipThemePalette p, string tag)
    {
        if (SnipThemePalette.ContrastRatio(p.IconPrimary, p.SurfaceBg) < 7.0)
            throw new InvalidOperationException(tag + " IconPrimary contrast < 7.0");
        if (SnipThemePalette.ContrastRatio(p.ActiveIcon, p.ActiveBg) < 4.5)
            throw new InvalidOperationException(tag + " ActiveIcon contrast < 4.5");
        if (SnipThemePalette.ContrastRatio(p.CancelIcon, p.CancelHoverBg) < 4.5)
            throw new InvalidOperationException(tag + " CancelIcon contrast < 4.5");
        if (SnipThemePalette.ContrastRatio(p.ConfirmIcon, p.ConfirmHoverBg) < 4.5)
            throw new InvalidOperationException(tag + " ConfirmIcon contrast < 4.5");
        if (SnipThemePalette.ContrastRatio(p.TextPrimary, p.PanelBg) < 7.0)
            throw new InvalidOperationException(tag + " TextPrimary contrast < 7.0");
        if (SnipThemePalette.ContrastRatio(p.TextMuted, p.PanelBg) < 4.5)
            throw new InvalidOperationException(tag + " TextMuted contrast < 4.5");
        if (SnipThemePalette.ContrastRatio(p.WarningText, p.WarningBg) < 4.5)
            throw new InvalidOperationException(tag + " WarningText contrast < 4.5");
        if (SnipThemePalette.ContrastRatio(p.SuccessText, p.SuccessBg) < 4.5)
            throw new InvalidOperationException(tag + " SuccessText contrast < 4.5");
        if (SnipThemePalette.ContrastRatio(p.TooltipText, p.TooltipBg) < 7.0)
            throw new InvalidOperationException(tag + " TooltipText contrast < 7.0");
        if (SnipThemePalette.ContrastRatio(p.TooltipShortcut, p.TooltipBg) < 4.5)
            throw new InvalidOperationException(tag + " TooltipShortcut contrast < 4.5");
    }
}
