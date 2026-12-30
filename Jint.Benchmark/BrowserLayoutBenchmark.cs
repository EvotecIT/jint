using BenchmarkDotNet.Attributes;
using Jint.Browser;
using Jint.Tests.Browser.Layout;

namespace Jint.Benchmark;

/// <summary>
/// A nested admin form with inherited theme tokens and grouped CSS selectors. Engine construction and HTML
/// parsing are excluded; this row owns one page and warms only its own geometry query.
/// </summary>
/// <remarks>
/// <see cref="QueryEndOfArticle"/> is the row with a text measurer: the last paragraph of a long article, whose top follows
/// from the text of all before it. No box is kept between reads, and the measurer answers only once for each text.
/// </remarks>
[MemoryDiagnoser]
public class BrowserLayoutBenchmark
{
    private Browser.Browser _browser = null!;
    private Page _page = null!;

    [GlobalSetup(Target = nameof(QuerySaveButton))]
    public async Task Setup()
    {
        _browser = new Browser.Browser();
        _page = await _browser.NewPageAsync();
        await _page.SetContentAsync(AdminSettingsDocument.Create());
    }

    [Benchmark]
    public Task<double> QuerySaveButton()
        => _page.EvaluateAsync<double>("document.querySelector('.btn.save').getBoundingClientRect().top");

    [GlobalSetup(Target = nameof(QueryEndOfArticle))]
    public async Task SetupArticle()
    {
        _browser = new Browser.Browser(new BrowserOptions { TextMeasurer = new HalfEmMeasurer() });
        _page = await _browser.NewPageAsync();
        await _page.SetContentAsync(string.Concat(Enumerable.Range(0, 400).Select(i =>
            $"<p>Paragraph {i} has <b>bold words</b> and <a href='#'>a link</a> in a sentence that is long enough to wrap when the window is narrow.</p>")));
    }

    [Benchmark]
    public Task<double> QueryEndOfArticle()
        => _page.EvaluateAsync<double>("document.querySelector('p:last-child').getBoundingClientRect().top");

    [GlobalCleanup]
    public async Task Cleanup() => await _browser.DisposeAsync();

    private sealed class HalfEmMeasurer : TextMeasurer
    {
        public override TextSize Measure(ReadOnlySpan<TextRun> runs, double availableWidth)
        {
            var width = 0d;
            foreach (var run in runs)
            {
                width += run.Text.Length * run.Style.FontSize / 2;
            }

            return availableWidth <= 0 ? new(64, 20 * Math.Ceiling(width / 64))
                : new(Math.Min(width, availableWidth), 20 * Math.Ceiling(width / availableWidth));
        }
    }
}
