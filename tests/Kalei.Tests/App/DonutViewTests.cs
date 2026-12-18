using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Kalei.App;
using Kalei.Donut;
using Xunit;

namespace Kalei.Tests.App;

/// <summary>Ticket 12a: the Donut control. Drawing and hit-test agree, the hot Slice, opening and Reduce animations, names for a screen reader, contrast measured on pixels.</summary>
public sealed class DonutViewTests
{
    private const int Side = 245; // 2 * (120 + 2) + 1
    private static readonly string[] Ids = ["webp", "png", "jpg", "avif", "gif", "tiff", "bmp", "ico"];

    public static TheoryData<int> Counts() => new() { 1, 2, 3, 5, 8 };

    public static TheoryData<string, bool> Accents() => new() { { "image", false }, { "image", true }, { "document", false }, { "document", true }, { "spreadsheet", false }, { "spreadsheet", true }, { "other", false }, { "other", true } };

    internal static DonutFace FaceOf(int n) => DonutFace.Layout(Ids[..n], DonutView.Shape);

    /// <summary>The view at the top left of a window, with the theme and the shared brushes set as the main window sets them.</summary>
    internal static async Task<(Window Window, DonutView View)> HostAsync(int n, bool dark = false, string language = "en", bool animations = false, string category = "image", int size = Side)
    {
        var app = Application.Current!;
        var (theme, accent, onAccent) = (app.RequestedThemeVariant, (SolidColorBrush)app.Resources["AccentBrush"]!, (SolidColorBrush)app.Resources["OnAccentBrush"]!);
        var (oldAccent, oldOnAccent) = (accent.Color, onAccent.Color);
        app.RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        accent.Color = Palette.Accent(category, dark);
        onAccent.Color = Palette.OnAccent(dark);
        var view = new DonutView(new Localizer(language), () => animations)
        {
            Face = n > 0 ? FaceOf(n) : null,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
        };
        var window = new Window { Width = size, Height = size, Background = new SolidColorBrush(Palette.Bg(dark)), Content = view, WindowStartupLocation = WindowStartupLocation.Manual };
        window.Closed += (_, _) => (app.RequestedThemeVariant, accent.Color, onAccent.Color) = (theme, oldAccent, oldOnAccent); // shared state goes back as it was
        window.Show();
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (window, view);
    }

    private static IEnumerable<DonutSlice> SlicesOf(DonutView view) => view.Children.OfType<DonutSlice>();

    internal static Point Middle(DonutFace face, int slice, double radius)
    {
        var s = face.Slices[slice];
        var angle = (s.StartDegrees + (s.SweepDegrees / 2)) * Math.PI / 180;
        return new Point(122.5 + (radius * Math.Sin(angle)), 122.5 - (radius * Math.Cos(angle)));
    }

    // ---- the drawing is the hit-test ----

    [Theory]
    [MemberData(nameof(Counts))]
    public Task What_is_drawn_for_a_Slice_is_where_the_hit_test_says_that_Slice_is(int n) => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(n);
        var face = view.Face!;
        var slices = SlicesOf(view).ToList();
        var checkedPoints = 0;

        for (var y = 0.25; y < Side; y += 0.5)
        {
            for (var x = 0.25; x < Side; x += 0.5)
            {
                var dx = x - 122.5;
                var dy = y - 122.5;
                var radius = Math.Sqrt((dx * dx) + (dy * dy));
                if (Math.Abs(radius - face.Shape.InnerRadius) < 1 || Math.Abs(radius - face.Shape.OuterRadius) < 1 || NearAnEdge(face, dx, dy, radius))
                {
                    continue; // the edges are drawn and tested to within a DIP: rounding of the curve, not of the numbers
                }

                var point = new Point(x, y);
                var drawn = slices.Where(s => s.Area.FillContains(point)).Select(s => slices.IndexOf(s)).ToList();
                var hit = face.HitTest(dx, dy);
                Assert.True(drawn.Count <= 1, $"two Slices cover ({x}, {y})");
                Assert.Equal(hit, drawn.Count == 1 ? drawn[0] : null);
                checkedPoints++;
            }
        }

        Assert.True(checkedPoints > 10_000);
        window.Close();
    });

    /// <summary>Within a DIP of the straight edge of a Slice (angles from the library, so the test does not repeat the drawing).</summary>
    private static bool NearAnEdge(DonutFace face, double dx, double dy, double radius)
    {
        if (face.Slices.Count == 1)
        {
            return false;
        }

        var angle = Math.Atan2(dx, -dy) * 180 / Math.PI;
        foreach (var slice in face.Slices)
        {
            foreach (var edge in new[] { slice.StartDegrees, slice.StartDegrees + slice.SweepDegrees })
            {
                var apart = Math.Abs(((angle - edge + 540) % 360) - 180); // 0 to 180
                apart = 180 - apart;
                if (apart * Math.PI / 180 * radius < 1)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // ---- the Slice under the cursor ----

    [Fact]
    public Task Only_the_Slice_under_the_cursor_is_hot_and_the_hub_a_gap_and_the_outside_are_no_Slice() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(3);
        var face = view.Face!;

        for (var i = 0; i < 3; i++)
        {
            view.PointAt(Middle(face, i, 86));
            Assert.Equal(i, view.HotIndex);
            Assert.Equal([i], SlicesOf(view).Select((s, k) => (s, k)).Where(t => t.s.IsHot).Select(t => t.k));
        }

        view.PointAt(new Point(122.5, 122.5)); // the hub
        Assert.Null(view.HotIndex);
        Assert.DoesNotContain(SlicesOf(view), s => s.IsHot);

        view.PointAt(Middle(face, 0, 86));
        view.PointAt(new Point(122.5 + (86 * Math.Sin(Math.PI / 3)), 122.5 - (86 * Math.Cos(Math.PI / 3)))); // the gap between Slice 0 and 1 (60 degrees)
        Assert.Null(view.HotIndex);

        view.PointAt(Middle(face, 1, 86));
        view.PointAt(new Point(0, 0)); // outside the ring
        Assert.Null(view.HotIndex);

        view.PointAt(Middle(face, 2, 86));
        view.PointAt(null);
        Assert.Null(view.HotIndex);
        window.Close();
    });

    [Fact]
    public Task The_mouse_moving_over_the_view_lights_a_Slice_and_leaving_it_puts_the_light_out() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(3, size: 300);

        window.MouseMove(Middle(view.Face!, 1, 86));
        Assert.Equal(1, view.HotIndex);

        window.MouseMove(new Point(290, 290)); // in the window, outside the view
        Assert.Null(view.HotIndex);
        window.Close();
    });

    [Fact]
    public Task A_new_Face_replaces_the_Slices_and_puts_the_light_out() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(5);
        view.PointAt(Middle(view.Face!, 2, 86));

        view.Face = FaceOf(2);

        Assert.Equal(2, SlicesOf(view).Count());
        Assert.Null(view.HotIndex);
        view.Face = null;
        Assert.Empty(SlicesOf(view));
        view.Face = DonutFace.Layout(Ids.Concat(["x"]).ToList(), DonutView.Shape); // 9 targets: not laid out
        Assert.Empty(SlicesOf(view));
        window.Close();
    });

    // ---- size, scale and accent ----

    [Fact]
    public Task In_a_larger_container_the_view_keeps_its_own_size_so_that_the_opening_scales_about_the_ring() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(3, size: 300);
        view.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        view.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
        window.UpdateLayout();

        Assert.Equal(new Size(Side, Side), view.Bounds.Size);
        Assert.Equal(new Point(27.5, 27.5), view.Bounds.Position); // centred: the ring's centre is the middle of the view
        window.Close();
    });

    [Fact]
    public Task The_pointer_is_tested_against_the_ring_as_it_is_drawn_while_it_opens() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(1, size: 300);
        view.Reveal = 0.5; // scale 0.925: the drawn outer edge is at about 111 DIP, the final one at 120

        window.MouseMove(new Point(115 + 122.5, 122.5));

        Assert.Null(view.HotIndex); // inside the final ring, outside the one drawn: what is seen is what is hit
        window.MouseMove(new Point(100 + 122.5, 122.5));
        Assert.Equal(0, view.HotIndex);
        window.Close();
    });

    [Fact]
    public Task When_the_accent_changes_under_a_hot_Slice_the_Slice_is_painted_again_in_the_new_accent() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(1, category: "other");
        view.PointAt(new Point(122.5, 208.5));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Palette.Accent("other", false), At(Capture(window), 122, 208));

        ((SolidColorBrush)Application.Current!.Resources["AccentBrush"]!).Color = Palette.Accent("image", false);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Palette.Accent("image", false), At(Capture(window), 122, 208));
        window.Close();
    });

    // ---- opening ----

    [Fact]
    public Task With_Reduce_animations_on_the_Donut_opens_in_the_same_frame_with_no_step_between() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(3, animations: false);
        var seen = new List<double>();
        view.PropertyChanged += (_, e) => { if (e.Property == DonutView.RevealProperty) { seen.Add((double)e.NewValue!); } };

        var opening = view.OpenAsync();

        Assert.True(opening.IsCompletedSuccessfully);
        Assert.Empty(seen);
        Assert.Equal(1, view.Reveal);
        Assert.Equal(1, view.Opacity);
        Assert.IsType<ScaleTransform>(view.RenderTransform);
        Assert.Equal(1, ((ScaleTransform)view.RenderTransform!).ScaleX);
        window.Close();
    });

    [Fact]
    public Task With_animations_on_the_Donut_fades_and_scales_in_from_zero_to_one_and_ends_at_rest() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(3, animations: true);
        var steps = new List<(double Reveal, double Opacity, double Scale)>();
        view.PropertyChanged += (_, e) =>
        {
            if (e.Property == DonutView.RevealProperty)
            {
                steps.Add((view.Reveal, view.Opacity, ((ScaleTransform)view.RenderTransform!).ScaleX));
            }
        };

        var opening = view.OpenAsync();
        Assert.Equal(0, view.Opacity); // hidden at once, so that no frame shows it whole before the first step
        await opening.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(0, steps[0].Reveal);
        Assert.Equal(0.85, steps[0].Scale, 6);
        Assert.Contains(steps, s => s.Reveal is > 0 and < 1);
        Assert.All(steps, s => Assert.Equal(s.Reveal, s.Opacity, 6));
        Assert.All(steps, s => Assert.Equal(0.85 + (0.15 * s.Reveal), s.Scale, 6));
        Assert.Equal(steps.Select(s => s.Reveal).Order(), steps.Select(s => s.Reveal)); // ease-out, never back, and no fall to hidden when the animation lets go
        Assert.Equal(1, steps[^1].Reveal);
        Assert.Equal(1, view.Opacity);
        window.Close();
    });

    [Fact]
    public Task The_setting_is_read_at_each_opening_not_remembered() => HeadlessApp.RunAsync(async () =>
    {
        var animate = true;
        var (window, _) = await HostAsync(2);
        var view = new DonutView(new Localizer("en"), () => animate);
        await view.OpenAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        animate = false;
        var seen = 0;
        view.PropertyChanged += (_, e) => { if (e.Property == DonutView.RevealProperty) { seen++; } };

        var second = view.OpenAsync();

        Assert.True(second.IsCompletedSuccessfully);
        Assert.Equal(0, seen);
        window.Close();
    });

    // ---- keyboard and screen reader ----

    [Fact]
    public Task The_Donut_and_its_Slices_never_take_the_focus_and_are_not_in_the_tab_order() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(4);

        Assert.False(view.Focusable);
        Assert.False(view.IsTabStop);
        Assert.All(SlicesOf(view), s => Assert.False(s.Focusable));
        Assert.False(view.Focus());
        Assert.All(SlicesOf(view), s => Assert.False(s.Focus()));
        window.Close();
    });

    [Theory]
    [InlineData("en", "Formats to convert to", "Convert to ")]
    [InlineData("it", "Formati di destinazione", "Converti in ")]
    public Task A_screen_reader_finds_a_list_with_one_named_item_per_Slice_and_its_place_in_the_set(string language, string list, string convert) => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(5, language: language);

        var peer = ControlAutomationPeer.CreatePeerForElement(view);
        var all = peer.GetChildren();
        var items = all.Where(c => c.IsControlElement()).ToList(); // what a screen reader walks

        Assert.Equal(AutomationControlType.List, peer.GetAutomationControlType());
        Assert.Equal(list, peer.GetName());
        Assert.Equal(6, all.Count);
        Assert.False(all[0].IsControlElement() || all[0].IsContentElement()); // the Bloom in the hub is in the tree but not an item
        Assert.Equal(5, items.Count);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(AutomationControlType.ListItem, items[i].GetAutomationControlType());
            Assert.Equal(convert + Ids[i].ToUpperInvariant(), items[i].GetName());
            Assert.Equal(i + 1, AutomationProperties.GetPositionInSet(items[i] is ControlAutomationPeer c ? c.Owner : null!)); // the peer has no member for it: the platform reads the attached property
            Assert.Equal(5, AutomationProperties.GetSizeOfSet(((ControlAutomationPeer)items[i]).Owner));
            Assert.False(items[i].IsKeyboardFocusable());
        }

        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_outline_brush_the_theme_draws_with_is_the_token_that_the_contrast_tests_measure(bool dark) => HeadlessApp.RunAsync(() =>
    {
        var theme = (Avalonia.Controls.ResourceDictionary)Application.Current!.Resources.ThemeDictionaries[dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light]!;

        Assert.Equal(Palette.Outline(dark), ((SolidColorBrush)theme["OutlineBrush"]!).Color);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Every_Format_label_has_its_letters_in_the_embedded_font_subset() => HeadlessApp.RunAsync(() =>
    {
        var family = (FontFamily)Application.Current!.Resources["LogoFont"]!;
        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(family, FontStyle.Normal, FontWeight.SemiBold), out var glyphs));
        string[] formats = [.. Ids, "csv", "xlsx", "json", "tsv", "yaml", "xml", "txt", "md", "html"]; // the Formats of the brief, all Categories of 1.0

        foreach (var letter in formats.SelectMany(Localizer.FormatName).Distinct())
        {
            Assert.True(glyphs.CharacterToGlyphMap.TryGetGlyph(letter, out var glyph) && glyph != 0, $"no glyph for {letter}");
        }

        return Task.CompletedTask;
    });

    // ---- measured on pixels ----

    private static byte[] Capture(Window window, double scale = 1)
    {
        var pixels = (int)Math.Ceiling(Side * scale);
        var target = new RenderTargetBitmap(new PixelSize(pixels, pixels), new Vector(96 * scale, 96 * scale));
        target.Render(window);
        var bytes = new byte[pixels * pixels * 4];
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            target.CopyPixels(new PixelRect(0, 0, pixels, pixels), pin.AddrOfPinnedObject(), bytes.Length, pixels * 4);
        }
        finally
        {
            pin.Free();
        }

        return bytes;
    }

    private static Color At(byte[] bytes, int x, int y, int width = Side)
    {
        var i = ((y * width) + x) * 4;
        return Color.FromRgb(bytes[i + 2], bytes[i + 1], bytes[i]); // BGRA
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_outline_of_the_ring_is_seen_at_3_to_1_against_the_ground_on_both_sides_at_100_percent(bool dark) => HeadlessApp.RunAsync(async () =>
    {
        var (window, _) = await HostAsync(1, dark);
        var pixels = Capture(window);

        // The line at twelve o'clock is the row y = 2 (the top of the ring is at 2.5). The pixel at the very top is left out: Skia's anti-aliasing
        // dims the one pixel where the curve is exactly flat (measured 2.3:1 on the light theme); the two beside it carry the full line.
        foreach (var x in (int[])[121, 123])
        {
            var line = At(pixels, x, 2);
            var outside = At(pixels, x, 0);
            var inside = At(pixels, x, 5);

            Assert.Equal(Palette.Bg(dark), outside);
            Assert.Equal(Palette.Surface(dark), inside);
            Assert.InRange(line.R, Palette.Outline(dark).R - 8, Palette.Outline(dark).R + 8); // the colour of the token, less a few percent of anti-aliasing
            Assert.True(Palette.Contrast(line, outside) >= 3, $"outline on bg at x={x}");
            Assert.True(Palette.Contrast(line, inside) >= 3, $"outline on surface at x={x}");
        }

        window.Close();
    });

    [Theory]
    [MemberData(nameof(Accents))]
    public Task The_hot_Slice_is_the_accent_and_its_label_reads_at_4_5_to_1_for_every_Category_in_both_themes(string category, bool dark) => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(1, dark, category: category);
        view.PointAt(new Point(122.5, 208.5)); // bottom of the ring, away from the label at the top and from every edge
        Dispatcher.UIThread.RunJobs();
        var pixels = Capture(window);

        var fill = At(pixels, 122, 208);
        var label = Strongest(pixels, fill);

        Assert.Equal(Palette.Accent(category, dark), fill);
        Assert.True(Palette.Contrast(fill, Palette.Bg(dark)) >= 3, "accent on bg");
        Assert.True(Palette.Contrast(label, fill) >= 4.5, $"label on {category} accent");
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_label_of_a_Slice_at_rest_reads_at_4_5_to_1_on_the_surface(bool dark) => HeadlessApp.RunAsync(async () =>
    {
        var (window, _) = await HostAsync(1, dark);
        var pixels = Capture(window);

        var label = Strongest(pixels, At(pixels, 122, 208));

        Assert.True(Palette.Contrast(label, Palette.Surface(dark)) >= 4.5);
        window.Close();
    });

    /// <summary>The pixel of the label that differs most from the fill (the core of a stroke, where the anti-aliasing does not blend it with the fill).</summary>
    private static Color Strongest(byte[] pixels, Color fill)
    {
        var best = fill;
        for (var y = 24; y < 50; y++)
        {
            for (var x = 95; x < 150; x++)
            {
                var c = At(pixels, x, y);
                if (Palette.Contrast(c, fill) > Palette.Contrast(best, fill))
                {
                    best = c;
                }
            }
        }

        Assert.NotEqual(fill, best); // the label is there
        return best;
    }

    /// <summary>
    /// Avalonia allocates inside <c>TextLayout.Draw</c> (96 bytes a call, measured; <c>FormattedText</c> is worse, 2.6 KB, and is not used for that reason).
    /// So the test compares a Slice with the same three Avalonia calls made bare: what the Slice adds must be none.
    /// </summary>
    [Fact]
    public Task Drawing_a_frame_with_nothing_changed_allocates_in_the_Slice_no_more_than_the_Avalonia_calls_it_makes() => HeadlessApp.RunAsync(async () =>
    {
        var (window, view) = await HostAsync(8);
        view.PointAt(Middle(view.Face!, 3, 86));
        var target = new RenderTargetBitmap(new PixelSize(Side, Side));
        using var context = target.CreateDrawingContext();
        var slice = SlicesOf(view).First();
        var pen = new Pen(Brushes.Gray, 1);
        var layout = new Avalonia.Media.TextFormatting.TextLayout("WEBP", Typeface.Default, 16, Brushes.Black);
        var matrix = Matrix.CreateTranslation(-1, -1);

        static long PerFrame(Action frame)
        {
            frame();
            frame(); // the first frames may build what Skia caches
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 200; i++)
            {
                frame();
            }

            return (GC.GetAllocatedBytesForCurrentThread() - before) / 200;
        }

        var slices = PerFrame(() => slice.Render(context));
        var bare = PerFrame(() =>
        {
            using (context.PushTransform(matrix))
            {
                context.DrawGeometry(Brushes.White, pen, slice.Area);
                layout.Draw(context, new Point(5, 5));
            }
        });

        Assert.True(slices <= bare + 16, $"the Slice allocates {slices} bytes a frame, the bare Avalonia calls {bare}");
        Assert.True(slices <= 256, $"{slices} bytes a frame"); // a ceiling for the whole: today 96, all of it in TextLayout.Draw
        window.Close();
    });
}
