using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace TeamRadio56.SimHub
{
    /// <summary>
    /// 설정 화면의 Nightshift 테마 — 대시 시리즈(nightshift-fsr2·ipad)와 같은 색과 모양.
    /// 검정 바탕에 어두운 패널, 오른쪽 위가 잘린 모서리, 라임 하나만 강조색, 작은 회색 라벨.
    /// 잘린 모서리의 삼각형은 그 칸이 알릴 것이 있을 때만 그 색으로 켠다 (대시의 경고 모서리와 같은 뜻).
    ///
    /// 템플릿은 XAML 없이 FrameworkElementFactory 로 — 화면 전체를 코드로 조립하는 이유와 같다
    /// (XAML 빌드 실패 지점을 없앤다). 콤보·슬라이더·글 칸·툴팁은 SimHub 테마에 맡긴다: 드랍다운 목록과
    /// 툴팁은 SimHub 쪽 배경 위에 그려져, 여기서 글자색을 박으면 밝은 테마에서 안 보인다.
    /// 문자열(Loc)은 쓰지 않는다 — 화면 글은 SettingsControl 에만 (build-check 가 거기서 키를 센다).
    /// </summary>
    internal static class NsTheme
    {
        // 색 — 대시 생성기(dashboards/nightshift-*/generate.mjs)의 이름을 따른다
        public static readonly Brush Ground = Solid(0x08, 0x09, 0x0A);      // 화면 바탕 (대시는 순검정)
        public static readonly Brush Panel = Solid(0x10, 0x12, 0x14);       // 칸
        public static readonly Brush PanelHover = Solid(0x17, 0x1A, 0x1D);  // 누를 수 있는 칸에 마우스
        public static readonly Brush Line = Solid(0x22, 0x26, 0x2A);        // 탭 아래 선, 꺼진 버튼 테두리
        public static readonly Brush LineStrong = Solid(0x3A, 0x3F, 0x45);  // 보조 버튼·토글 테두리
        public static readonly Brush Ink = Solid(0xF2, 0xF4, 0xF5);         // 글
        public static readonly Brush Dim = Solid(0x9A, 0xA1, 0xA7);         // 라벨, 설명
        public static readonly Brush Faint = Solid(0x5E, 0x65, 0x6B);       // 꺼진 글, 토글 손잡이
        public static readonly Brush Lime = Solid(0xC8, 0xF0, 0x00);        // 시리즈의 강조색 하나
        public static readonly Brush LimeHover = Solid(0x1F, 0x26, 0x00);   // 주 버튼에 마우스
        public static readonly Brush LimePress = Solid(0x2E, 0x38, 0x00);
        public static readonly Brush Mint = Solid(0x3D, 0xDC, 0xB0);        // 잘 됨 (대시의 배터리색)
        public static readonly Brush Amber = Solid(0xFF, 0xB0, 0x00);       // 주의
        public static readonly Brush Red = Solid(0xFF, 0x52, 0x47);         // 실패·꺼짐 (대시 빨강보다 조금 밝게 — 글씨라서)
        public static readonly Brush Hover = Solid(0x16, 0x19, 0x1C);       // 보조 버튼에 마우스
        public static readonly Brush Press = Solid(0x1E, 0x22, 0x26);

        /// <summary>워드마크·큰 숫자·이름. Windows 10 부터 들어 있는 DIN 계열 — 없으면 Segoe UI, 한글은 시스템 글꼴로.</summary>
        public static readonly FontFamily Display = new FontFamily("Bahnschrift, Segoe UI");
        public static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas");

        private static Brush Solid(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Color ColorOf(Brush brush)
        {
            return ((SolidColorBrush)brush).Color;
        }

        // -- 스타일 ----------------------------------------------------------------

        private static Style _primary, _secondary, _toggle, _tabControl, _tabItem;

        /// <summary>패널의 주 동작 (설치·업데이트) — 라임 테두리와 글자.</summary>
        public static Style PrimaryButton => _primary ?? (_primary = MakeButtonStyle(true));

        /// <summary>그 밖의 버튼 — 회색 테두리.</summary>
        public static Style SecondaryButton => _secondary ?? (_secondary = MakeButtonStyle(false));

        /// <summary>켜기/끄기 — 체크박스를 스위치 모양으로 (켜면 손잡이가 오른쪽, 라임).</summary>
        public static Style Toggle => _toggle ?? (_toggle = MakeToggleStyle());

        public static Style TabControlStyle => _tabControl ?? (_tabControl = MakeTabControlStyle());

        /// <summary>탭 머리 — 회색 글, 고른 탭은 흰 글에 라임 밑줄 (대시의 기어 밑줄).</summary>
        public static Style TabItemStyle => _tabItem ?? (_tabItem = MakeTabItemStyle());

        private static Style MakeButtonStyle(bool primary)
        {
            var box = new FrameworkElementFactory(typeof(CutPanel));
            box.SetValue(CutPanel.FillProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            box.SetValue(CutPanel.StrokeProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            box.SetValue(CutPanel.StrokeThicknessProperty, 1.5);
            box.SetValue(CutPanel.CutProperty, 7.0);
            box.SetValue(CutPanel.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            content.SetValue(ContentPresenter.ContentTemplateProperty,
                new TemplateBindingExtension(ContentControl.ContentTemplateProperty));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            box.AppendChild(content);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = box };

            var s = new Style(typeof(Button));
            s.Setters.Add(new Setter(Control.TemplateProperty, template));
            s.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            s.Setters.Add(new Setter(Control.BorderBrushProperty, primary ? Lime : LineStrong));
            s.Setters.Add(new Setter(Control.ForegroundProperty, primary ? Lime : Ink));
            s.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            s.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(14, 6, 14, 6)));
            s.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            // 점선 포커스 사각형 대신 테두리를 밝혀 키보드 포커스를 보인다 (아래 트리거)
            s.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            s.Triggers.Add(When(UIElement.IsMouseOverProperty, true, Control.BackgroundProperty,
                primary ? LimeHover : Hover));
            s.Triggers.Add(When(ButtonBase.IsPressedProperty, true, Control.BackgroundProperty,
                primary ? LimePress : Press));
            s.Triggers.Add(When(UIElement.IsKeyboardFocusedProperty, true, Control.BorderBrushProperty, Ink));
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(Control.ForegroundProperty, Faint));
            off.Setters.Add(new Setter(Control.BorderBrushProperty, Line));
            off.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            off.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Arrow));
            s.Triggers.Add(off);
            return s;
        }

        private static Style MakeToggleStyle()
        {
            var root = new FrameworkElementFactory(typeof(Grid));
            root.SetValue(FrameworkElement.WidthProperty, 40.0);
            root.SetValue(FrameworkElement.HeightProperty, 20.0);
            root.SetValue(System.Windows.Controls.Panel.BackgroundProperty, Brushes.Transparent);   // 손잡이 밖도 눌리게
            var track = new FrameworkElementFactory(typeof(Border)) { Name = "track" };
            track.SetValue(Border.BorderBrushProperty, LineStrong);
            track.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
            var knob = new FrameworkElementFactory(typeof(Border)) { Name = "knob" };
            knob.SetValue(FrameworkElement.WidthProperty, 12.0);
            knob.SetValue(FrameworkElement.HeightProperty, 12.0);
            knob.SetValue(FrameworkElement.MarginProperty, new Thickness(4, 0, 4, 0));
            knob.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            knob.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            knob.SetValue(Border.BackgroundProperty, Faint);
            root.AppendChild(track);
            root.AppendChild(knob);
            var template = new ControlTemplate(typeof(CheckBox)) { VisualTree = root };
            // 뒤의 트리거가 이긴다 — 켜짐의 라임이 마우스 회색을 덮고, 키보드 포커스는 흰 테두리
            template.Triggers.Add(When(UIElement.IsMouseOverProperty, true, Border.BorderBrushProperty, Dim, "track"));
            var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(Border.BorderBrushProperty, Lime, "track"));
            on.Setters.Add(new Setter(Border.BackgroundProperty, Lime, "knob"));
            on.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "knob"));
            template.Triggers.Add(on);
            template.Triggers.Add(When(UIElement.IsKeyboardFocusedProperty, true, Border.BorderBrushProperty, Ink, "track"));
            template.Triggers.Add(When(UIElement.IsEnabledProperty, false, UIElement.OpacityProperty, 0.4));

            var s = new Style(typeof(CheckBox));
            s.Setters.Add(new Setter(Control.TemplateProperty, template));
            s.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            s.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            s.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left));
            return s;
        }

        private static Style MakeTabControlStyle()
        {
            var dock = new FrameworkElementFactory(typeof(DockPanel));
            dock.SetValue(DockPanel.LastChildFillProperty, true);
            var strip = new FrameworkElementFactory(typeof(TabPanel));
            strip.SetValue(System.Windows.Controls.Panel.IsItemsHostProperty, true);
            strip.SetValue(DockPanel.DockProperty, Dock.Top);
            strip.SetValue(KeyboardNavigation.TabIndexProperty, 1);
            var rule = new FrameworkElementFactory(typeof(Border));
            rule.SetValue(FrameworkElement.HeightProperty, 1.0);
            rule.SetValue(Border.BackgroundProperty, Line);
            rule.SetValue(DockPanel.DockProperty, Dock.Top);
            var content = new FrameworkElementFactory(typeof(ContentPresenter)) { Name = "PART_SelectedContentHost" };
            content.SetValue(ContentPresenter.ContentProperty,
                new TemplateBindingExtension(System.Windows.Controls.TabControl.SelectedContentProperty));
            content.SetValue(ContentPresenter.ContentTemplateProperty,
                new TemplateBindingExtension(System.Windows.Controls.TabControl.SelectedContentTemplateProperty));
            content.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 14, 0, 0));
            dock.AppendChild(strip);
            dock.AppendChild(rule);
            dock.AppendChild(content);

            var s = new Style(typeof(System.Windows.Controls.TabControl));
            s.Setters.Add(new Setter(Control.TemplateProperty,
                new ControlTemplate(typeof(System.Windows.Controls.TabControl)) { VisualTree = dock }));
            return s;
        }

        private static Style MakeTabItemStyle()
        {
            // 글자색·크기는 TabItem 이 아니라 머리 글(ContentPresenter)에 — TabItem 에 박으면 탭 내용까지 물려받는다
            var root = new FrameworkElementFactory(typeof(StackPanel));
            root.SetValue(System.Windows.Controls.Panel.BackgroundProperty, Brushes.Transparent);
            root.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 24, 0));
            var head = new FrameworkElementFactory(typeof(ContentPresenter)) { Name = "head" };
            head.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(HeaderedContentControl.HeaderProperty));
            head.SetValue(ContentPresenter.ContentTemplateProperty,
                new TemplateBindingExtension(HeaderedContentControl.HeaderTemplateProperty));
            head.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 4, 0, 7));
            head.SetValue(TextElement.ForegroundProperty, Dim);
            head.SetValue(TextElement.FontSizeProperty, 14.0);
            head.SetValue(TextElement.FontWeightProperty, FontWeights.SemiBold);
            var bar = new FrameworkElementFactory(typeof(Border)) { Name = "bar" };
            bar.SetValue(FrameworkElement.HeightProperty, 3.0);
            bar.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            root.AppendChild(head);
            root.AppendChild(bar);
            var template = new ControlTemplate(typeof(System.Windows.Controls.TabItem)) { VisualTree = root };
            template.Triggers.Add(When(UIElement.IsMouseOverProperty, true, TextElement.ForegroundProperty, Ink, "head"));
            template.Triggers.Add(When(UIElement.IsKeyboardFocusedProperty, true, Border.BackgroundProperty, Dim, "bar"));
            var selected = new Trigger { Property = System.Windows.Controls.TabItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(TextElement.ForegroundProperty, Ink, "head"));
            selected.Setters.Add(new Setter(Border.BackgroundProperty, Lime, "bar"));
            template.Triggers.Add(selected);

            var s = new Style(typeof(System.Windows.Controls.TabItem));
            s.Setters.Add(new Setter(Control.TemplateProperty, template));
            s.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            s.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            return s;
        }

        private static Trigger When(DependencyProperty when, object value, DependencyProperty set, object to,
                                       string target = null)
        {
            var t = new Trigger { Property = when, Value = value };
            t.Setters.Add(target == null ? new Setter(set, to) : new Setter(set, to, target));
            return t;
        }

        /// <summary>
        /// SimHub 컨트롤(콤보·슬라이더·글 칸)이 MahApps 강조색을 동적 리소스로 읽으면 그 색을 라임으로 — 이 화면
        /// 안에서만. SimHub 이 그 키를 쓰지 않으면 아무 일도 없다 (어느 키를 쓰는지는 PC 에서 확인).
        /// </summary>
        public static void AccentResources(ResourceDictionary rd)
        {
            Color lime = ColorOf(Lime);
            foreach (string key in new[] { "AccentColor", "AccentBaseColor", "HighlightColor",
                                           "MahApps.Colors.Accent", "MahApps.Colors.AccentBase", "MahApps.Colors.Highlight" })
                rd[key] = lime;
            foreach (string key in new[] { "AccentColorBrush", "AccentColorBrush2", "AccentColorBrush3", "AccentColorBrush4",
                                           "AccentBaseColorBrush", "HighlightBrush",
                                           "MahApps.Brushes.Accent", "MahApps.Brushes.Accent2", "MahApps.Brushes.Accent3",
                                           "MahApps.Brushes.Accent4", "MahApps.Brushes.AccentBase", "MahApps.Brushes.Highlight" })
                rd[key] = Lime;
        }

        /// <summary>대시의 "////" 표시 — 배너와 워드마크 옆.</summary>
        public static TextBlock Slashes(int count, Brush brush, double size)
        {
            var t = new TextBlock
            {
                Text = new string('/', count),
                Foreground = brush,
                FontFamily = Display,
                FontSize = size,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
            };
            System.Windows.Automation.AutomationProperties.SetName(t, "");
            return t;
        }

        /// <summary>글자 사이를 띄운 워드마크 (TextBlock 에는 자간이 없어 글자 사이에 가는 공백을 넣는다).</summary>
        public static string Spaced(string latin)
        {
            return string.Join(" ", latin.ToCharArray());
        }
    }

    /// <summary>
    /// 오른쪽 위가 잘린 칸 — 대시 시리즈의 칸 모양. CornerFill 을 주면 잘려 나간 삼각형을 그 색으로 켠다
    /// (그 칸에 알릴 것이 있다는 표시). 버튼 템플릿의 바탕으로도 쓴다 (Fill·Stroke·Padding 을 TemplateBinding).
    /// </summary>
    public class CutPanel : Decorator
    {
        public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
            "Fill", typeof(Brush), typeof(CutPanel),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
            "Stroke", typeof(Brush), typeof(CutPanel),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
            "StrokeThickness", typeof(double), typeof(CutPanel),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty CutProperty = DependencyProperty.Register(
            "Cut", typeof(double), typeof(CutPanel),
            new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty CornerFillProperty = DependencyProperty.Register(
            "CornerFill", typeof(Brush), typeof(CutPanel),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(
            "Padding", typeof(Thickness), typeof(CutPanel),
            new FrameworkPropertyMetadata(new Thickness(0),
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

        public Brush Fill
        {
            get { return (Brush)GetValue(FillProperty); }
            set { SetValue(FillProperty, value); }
        }

        public Brush Stroke
        {
            get { return (Brush)GetValue(StrokeProperty); }
            set { SetValue(StrokeProperty, value); }
        }

        public double StrokeThickness
        {
            get { return (double)GetValue(StrokeThicknessProperty); }
            set { SetValue(StrokeThicknessProperty, value); }
        }

        public double Cut
        {
            get { return (double)GetValue(CutProperty); }
            set { SetValue(CutProperty, value); }
        }

        public Brush CornerFill
        {
            get { return (Brush)GetValue(CornerFillProperty); }
            set { SetValue(CornerFillProperty, value); }
        }

        public Thickness Padding
        {
            get { return (Thickness)GetValue(PaddingProperty); }
            set { SetValue(PaddingProperty, value); }
        }

        protected override Size MeasureOverride(Size constraint)
        {
            Thickness p = Padding;
            double h = p.Left + p.Right, v = p.Top + p.Bottom;
            UIElement child = Child;
            if (child == null)
                return new Size(h, v);
            child.Measure(new Size(Math.Max(0, constraint.Width - h), Math.Max(0, constraint.Height - v)));
            return new Size(child.DesiredSize.Width + h, child.DesiredSize.Height + v);
        }

        protected override Size ArrangeOverride(Size size)
        {
            Thickness p = Padding;
            UIElement child = Child;
            if (child != null)
                child.Arrange(new Rect(p.Left, p.Top,
                    Math.Max(0, size.Width - p.Left - p.Right), Math.Max(0, size.Height - p.Top - p.Bottom)));
            return size;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0)
                return;
            double c = Math.Max(0, Math.Min(Cut, Math.Min(w, h) / 2));
            Brush stroke = Stroke;
            double t = stroke != null ? StrokeThickness : 0;
            double o = t / 2;   // 테두리가 칸 안쪽에 들어오게 반 굵기만큼 들인다

            var shape = new StreamGeometry();
            using (StreamGeometryContext g = shape.Open())
            {
                g.BeginFigure(new Point(o, o), true, true);
                g.PolyLineTo(new[]
                {
                    new Point(w - c - o * 0.4, o),
                    new Point(w - o, c + o * 0.4),
                    new Point(w - o, h - o),
                    new Point(o, h - o),
                }, true, false);
            }
            shape.Freeze();
            dc.DrawGeometry(Fill, t > 0 ? new Pen(stroke, t) : null, shape);

            Brush corner = CornerFill;
            if (corner != null && c > 4)
            {
                // 잘려 나간 삼각형 — 대각선에서 조금 떨어뜨려 칸과 따로 읽히게
                const double gap = 3;
                var tri = new StreamGeometry();
                using (StreamGeometryContext g = tri.Open())
                {
                    g.BeginFigure(new Point(w - c + gap * 1.4, 0), true, true);
                    g.PolyLineTo(new[] { new Point(w, 0), new Point(w, c - gap * 1.4) }, true, false);
                }
                tri.Freeze();
                dc.DrawGeometry(corner, null, tri);
            }
        }
    }
}
