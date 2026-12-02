using System.IO.Abstractions;
using System.Text.Json;
using Kavita.API.Services;
using Kavita.Common.Extensions;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Extensions;
using Kavita.Models.Images;
using Kavita.Services.Images;
using Kavita.Services.Images.ImageSteps;
using Kavita.Services.Scanner;
using Microsoft.Extensions.Logging;
using NetVips;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests.Images;

/// <summary>
/// Manual check for the Kobo page encoding: JPEG quality, enlarging small pages or not, and passing pages through.
/// <see cref="GenerateGallery"/> uses the first grayscale archive in Test Data/KoboOptimizationService and writes
/// kobo-quality.html; <see cref="GenerateColorGallery"/> uses every archive named color-*.cbz there, skips the
/// grayscale step, and writes kobo-quality-color.html. Uncomment the [Fact], run it, then open the page it prints.
/// The error is measured against a lossless render at the same size, so it only scores the JPEG loss, not the resize
/// </summary>
public class KoboQualityComparison(ITestOutputHelper output) : AbstractImageTest
{
    private const int DeviceWidth = 1264;
    private const int DeviceHeight = 1680;
    private const int FallbackQuality = 80;
    private const int DiffAmplification = 8;
    private const string ColorPrefix = "color-";
    private static readonly int[] Qualities = [60, 70, 75, 80, 85, 90];

    private static readonly string ArchiveDirectory =
        Path.GetFullPath(Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/KoboOptimizationService"));

    private readonly ImagePipeline _pipeline = new(Substitute.For<ILogger<ImagePipeline>>());
    private readonly DirectoryService _directoryService = new(Substitute.For<ILogger<DirectoryService>>(), new FileSystem());
    private bool _color;

    protected override string OutputDirectory =>
        Path.Join(ImageServiceDirectory, _color ? "KoboQualityColor" : "KoboQuality");

    private string PagesDirectory => Path.Join(OutputDirectory, "pages_output");

    // [Fact]
    public void GenerateGallery()
    {
        var archive = Archives().FirstOrDefault(a => !Path.GetFileName(a).StartsWith(ColorPrefix));
        Assert.NotNull(archive);

        Generate([archive], "kobo-quality.html", "Kobo page quality");
    }

    // [Fact]
    public void GenerateColorGallery()
    {
        var archives = Archives().Where(a => Path.GetFileName(a).StartsWith(ColorPrefix)).ToList();
        Assert.NotEmpty(archives);

        _color = true;
        Generate(archives, "kobo-quality-color.html", "Kobo page quality, color");
    }

    private static IEnumerable<string> Archives()
    {
        return Directory.EnumerateFiles(ArchiveDirectory)
            .Where(f => !Path.GetFileName(f).Contains("_output"))
            .Where(Parser.IsArchive)
            .Order();
    }

    private void Generate(List<string> archives, string htmlName, string title)
    {
        ClearOutputs();
        _directoryService.ClearAndDeleteDirectory(PagesDirectory);

        try
        {
            var archiveService = new ArchiveService(Substitute.For<ILogger<ArchiveService>>(), _directoryService,
                Substitute.For<IMediaErrorService>());
            var variants = BuildVariants();
            var totals = variants.ToDictionary(v => v.Key, _ => new VariantTotal());
            var rows = new List<GalleryRow>();
            long sourceBytes = 0;
            var pageCount = 0;

            foreach (var archive in archives)
            {
                var stem = Path.GetFileNameWithoutExtension(archive);
                var archivePages = Path.Join(PagesDirectory, stem);
                archiveService.ExtractArchive(archive, archivePages);

                var pages = _directoryService.GetFilesWithExtension(archivePages, Parser.ImageFileExtensions)
                    .OrderByNatural(Path.GetFileNameWithoutExtension)
                    .ToList();
                Assert.NotEmpty(pages);
                sourceBytes += pages.Sum(p => new FileInfo(p).Length);
                pageCount += pages.Count;

                var galleryPages = PickGalleryPages(pages);
                foreach (var page in pages)
                {
                    var inGallery = galleryPages.Contains(page);
                    var named = Path.Join(archivePages, $"{stem}-{Path.GetFileName(page)}");
                    var cells = new List<GalleryCell>();
                    if (inGallery)
                    {
                        var sourceCopy = OutputPath(named, "source", Path.GetExtension(page));
                        File.Copy(page, sourceCopy, overwrite: true);
                        cells.Add(Cell("Source", sourceCopy, $"as stored in the archive, {DescribeSize(page)}"));
                    }

                    foreach (var variant in variants)
                    {
                        var result = Encode(page, variant);
                        totals[variant.Key].Add(result);
                        if (!inGallery) continue;

                        var file = OutputPath(named, variant.Key, ".jpg");
                        File.WriteAllBytes(file, result.Data);
                        File.WriteAllBytes(OutputPath(named, variant.Key + "-diff", ".png"), result.Diff);
                        cells.Add(Cell(variant.Label, file,
                            $"off by {FormatError(result.Psnr)}, {result.Data.Length / 1024.0:0} KB{(result.PassedThrough ? ", passed through" : "")}"));
                    }

                    if (inGallery)
                    {
                        rows.Add(new GalleryRow($"{stem} / {Path.GetFileName(page)}", cells));
                    }
                }
            }

            var summary = variants.Select(v => totals[v.Key].ToSummary(v.Label, sourceBytes)).ToList();
            foreach (var line in summary)
            {
                output.WriteLine($"{line.Label}: {line.TotalKb:0} KB ({line.VsSource:0.00}x source), typical page off by {line.TypicalError}, worst page off by {line.WorstError} (PSNR median {line.MedianPsnr}, worst {line.WorstPsnr})");
            }

            var sources = string.Join(", ", archives.Select(Path.GetFileName));
            var script = ZoomerScript
                .Replace("{{SUMMARY}}", JsonSerializer.Serialize(summary))
                .Replace("{{SOURCE}}", JsonSerializer.Serialize($"{sources}: {pageCount} pages, {sourceBytes / 1024.0:0} KB of images"))
                .Replace("{{AMP}}", DiffAmplification.ToString());
            output.WriteLine(WriteGallery(htmlName, title, rows, script));
        }
        finally
        {
            _directoryService.ClearAndDeleteDirectory(PagesDirectory);
        }
    }

    private static string DescribeSize(string page)
    {
        var info = Measure(page);
        var fits = info.Width <= DeviceWidth && info.Height <= DeviceHeight;
        return $"{info.Width}x{info.Height}, {(fits ? "fits the screen, so shrink-only leaves it as is" : "larger than the screen, so both variants shrink it")}";
    }

    /// <summary>
    /// First, last, middle and the widest page (usually a two-page spread)
    /// </summary>
    private static HashSet<string> PickGalleryPages(List<string> pages)
    {
        var widest = pages.MaxBy(p =>
        {
            using var header = Image.NewFromFile(p, access: Enums.Access.Sequential);
            return (double) header.Width / header.Height;
        })!;

        return [pages[0], pages[pages.Count / 2], widest, pages[^1]];
    }

    private static List<Variant> BuildVariants()
    {
        var enlarge = new FitToStep(DeviceWidth, DeviceHeight);
        var shrink = new FitWithinStep(DeviceWidth, DeviceHeight);

        return
        [
            ..Qualities.Select(q => new Variant($"enlarge-q{q}", $"Enlarge q{q}", enlarge, q, false)),
            ..Qualities.Select(q => new Variant($"shrink-q{q}", $"Shrink only q{q}", shrink, q, false)),
            new Variant("passthrough", $"Pass-through, else shrink q{FallbackQuality}", shrink, FallbackQuality, true),
        ];
    }

    private EncodeResult Encode(string page, Variant variant)
    {
        var steps = new List<IImageStep> { variant.Resize };
        if (!_color)
        {
            steps.Add(new GreyscaleStep());
        }

        var reference = _pipeline.Render(new ImageSource.FromFile(page), new ImageRender(EncodeFormat.PNG, steps)).Data;

        if (variant.PassThrough && CanPassThrough(page))
        {
            var original = File.ReadAllBytes(page);
            return Compare(original, reference, passedThrough: true);
        }

        var encoded = _pipeline.Render(new ImageSource.FromFile(page), new ImageRender(EncodeFormat.JPEG, steps, variant.Quality)).Data;
        return Compare(encoded, reference, passedThrough: false);
    }

    /// <summary>
    /// A greyscale JPEG that already fits the screen gains nothing from being decoded and encoded again
    /// </summary>
    private static bool CanPassThrough(string page)
    {
        var info = Measure(page);
        return info.Loader.StartsWith("jpeg") && info.Bands == 1 && info.Width <= DeviceWidth && info.Height <= DeviceHeight;
    }

    private static EncodeResult Compare(byte[] encoded, byte[] reference, bool passedThrough)
    {
        using var a = Image.NewFromBuffer(encoded).Cast(Enums.BandFormat.Float);
        using var b = Image.NewFromBuffer(reference).Cast(Enums.BandFormat.Float);
        using var difference = a - b;
        using var squared = difference * difference;
        var mse = squared.Avg();
        var psnr = mse == 0 ? double.PositiveInfinity : 10 * Math.Log10(255 * 255 / mse);

        using var abs = difference.Abs();
        using var amplified = abs * DiffAmplification;
        using var diff = amplified.Cast(Enums.BandFormat.Uchar);
        return new EncodeResult(encoded, diff.PngsaveBuffer(), psnr, passedThrough);
    }

    private static string FormatPsnr(double psnr) => double.IsPositiveInfinity(psnr) ? "lossless" : $"{psnr:0.0} dB";

    // PSNR back to the root-mean-square error: how many shades (of 255) a pixel is off by, on average
    private static string FormatError(double psnr) =>
        double.IsPositiveInfinity(psnr) ? "0 shades" : $"{255 / Math.Pow(10, psnr / 20):0.0} shades";

    private sealed record Variant(string Key, string Label, IResizeStep Resize, int Quality, bool PassThrough);

    private sealed record EncodeResult(byte[] Data, byte[] Diff, double Psnr, bool PassedThrough);

    private sealed record SummaryLine(string Label, double TotalKb, double VsSource, string TypicalError, string WorstError,
        string MedianPsnr, string WorstPsnr, int PassedThrough);

    private sealed class VariantTotal
    {
        private long _bytes;
        private int _passedThrough;
        private readonly List<double> _psnr = [];

        public void Add(EncodeResult result)
        {
            _bytes += result.Data.Length;
            _passedThrough += result.PassedThrough ? 1 : 0;
            _psnr.Add(result.Psnr);
        }

        public SummaryLine ToSummary(string label, long sourceBytes)
        {
            // Median, not mean: a near-blank page scores a very high PSNR and drags a mean up
            var sorted = _psnr.Order().ToList();
            var median = sorted.Count == 0 ? double.PositiveInfinity : sorted[sorted.Count / 2];
            var worst = sorted.Count == 0 ? double.PositiveInfinity : sorted[0];
            return new SummaryLine(label, _bytes / 1024.0, (double) _bytes / sourceBytes, FormatError(median),
                FormatError(worst), FormatPsnr(median), FormatPsnr(worst), _passedThrough);
        }
    }

    private const string ZoomerScript = """
        const summary = {{SUMMARY}};
        const amp = {{AMP}};

        const style = document.createElement('style');
        style.textContent = `
          .summary { border-collapse: collapse; margin-bottom: 1rem; }
          .summary th, .summary td { border: 1px solid var(--border); padding: 0.25rem 0.5rem; text-align: right; }
          .summary th:first-child, .summary td:first-child { text-align: left; }
          .loupe { position: fixed; left: 0; right: 0; bottom: 0; display: none; flex-wrap: wrap; gap: 0.5rem; padding: 0.5rem;
            background: var(--page-bg); border-top: 1px solid var(--border); z-index: 2; max-height: 60vh; overflow-y: auto; }
          .loupe.open { display: flex; }
          .loupe figure { margin: 0; }
          .loupe figcaption { font-size: 0.75rem; color: var(--muted); }
          .loupe canvas { display: block; image-rendering: pixelated; background: #000; }
          .frame img { cursor: crosshair; }
        `;
        document.head.appendChild(style);

        const source = document.createElement('p');
        source.textContent = {{SOURCE}};
        const table = document.createElement('table');
        table.className = 'summary';
        table.innerHTML = '<tr><th>Variant</th><th>Total KB</th><th>vs source</th><th>Typical page off by</th><th>Worst page off by</th><th>Median PSNR</th><th>Worst PSNR</th><th>Passed through</th></tr>' +
          summary.map(s => `<tr><td>${s.Label}</td><td>${s.TotalKb.toFixed(0)}</td><td>${s.VsSource.toFixed(2)}x</td><td>${s.TypicalError}</td><td>${s.WorstError}</td><td>${s.MedianPsnr}</td><td>${s.WorstPsnr}</td><td>${s.PassedThrough}</td></tr>`).join('');
        const help = document.createElement('p');
        help.textContent = '"Off by" is the average difference per pixel from a lossless render of the same page, in shades out of 255 (root-mean-square): 3 shades means a pixel of 200 comes back as about 197 or 203. Lower is better. PSNR is the same number on a log scale: every +6 dB halves it.';
        rowsEl.before(source, help, table);

        const controls = document.querySelector('.controls');
        controls.insertAdjacentHTML('beforeend', `
          <label><input id="showDiff" type="checkbox"> Difference x${amp}</label>
          <label><input id="showLoupe" type="checkbox" checked> Zoomer</label>
          <label>Zoomer <select id="loupeMag"><option>2</option><option selected>4</option><option>8</option><option>16</option></select>x</label>
          <label>Size <select id="loupeSize"><option>128</option><option selected>192</option><option>256</option></select>px</label>`);

        const showDiff = document.getElementById('showDiff');
        function applyDiff() {
          for (const img of rowsEl.querySelectorAll('img')) {
            if (!img.dataset.src) img.dataset.src = img.getAttribute('src');
            const isSource = img.closest('.cell').querySelector('h3').textContent === 'Source';
            img.src = showDiff.checked && !isSource ? img.dataset.src.replace(/_output\.jpg$/, '-diff_output.png') : img.dataset.src;
          }
        }
        showDiff.addEventListener('change', applyDiff);
        sample.addEventListener('change', applyDiff);

        const loupe = document.createElement('div');
        loupe.className = 'loupe';
        document.body.appendChild(loupe);
        let loupeRow = null;

        // Every cell shows the same spot of the page, as a share of its width, so an enlarged and a shrink-only page line up
        rowsEl.addEventListener('mousemove', e => {
          if (!document.getElementById('showLoupe').checked || e.target.tagName !== 'IMG') return;
          const row = e.target.closest('.row');
          const imgs = [...row.querySelectorAll('img')];
          const size = Number(document.getElementById('loupeSize').value);
          if (loupeRow !== row || loupe.querySelectorAll('canvas').length !== imgs.length || loupe.querySelector('canvas').width !== size) {
            loupeRow = row;
            loupe.innerHTML = imgs.map(i => `<figure><figcaption>${i.closest('.cell').querySelector('h3').textContent}</figcaption><canvas width="${size}" height="${size}"></canvas></figure>`).join('');
          }
          loupe.classList.add('open');

          const box = e.target.getBoundingClientRect();
          const fx = (e.clientX - box.left) / box.width;
          const fy = (e.clientY - box.top) / box.height;
          const widest = Math.max(...imgs.map(i => i.naturalWidth));
          const share = size / Number(document.getElementById('loupeMag').value) / widest;

          loupe.querySelectorAll('canvas').forEach((canvas, n) => {
            const img = imgs[n];
            const span = share * img.naturalWidth;
            const ctx = canvas.getContext('2d');
            ctx.imageSmoothingEnabled = false;
            ctx.fillStyle = '#000';
            ctx.fillRect(0, 0, size, size);
            ctx.drawImage(img, fx * img.naturalWidth - span / 2, fy * img.naturalHeight - span / 2, span, span, 0, 0, size, size);
          });
        });
        rowsEl.addEventListener('mouseleave', () => loupe.classList.remove('open'));

        zoom.value = '0.25';
        applyZoom();
        """;
}
