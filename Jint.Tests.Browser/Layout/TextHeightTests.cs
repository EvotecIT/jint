#nullable enable

using Jint.Browser;

namespace Jint.Tests.Browser.Layout;

/// <summary>
/// What a <see cref="TextMeasurer"/> changes in the heights of a page: a box is as tall as its text, in rows of 16px. A line
/// of <see cref="FixedTextMeasurer"/> is 20px high, and <see cref="Words"/> takes three of them in 200px, so four rows.
/// </summary>
public sealed class TextHeightTests
{
    private const string Words = "aaaaaaaaa aaaaaaaaa aaaaaaaaa aaaaaaaaa aaaaaaaaa";

    private const string Reset = "<!doctype html><style>body { margin: 0 } .w { width: 200px }</style>";

    /// <summary>
    /// <c>max(text rows, 1 + rows of its inline children) + rows of its block children</c>, where the text is as high as its
    /// lines (https://www.w3.org/TR/CSS2/visudet.html#line-height) at the content width of the box.
    /// </summary>
    [TestCase("<p id=x>ab</p>", 32, 16)]
    [TestCase("<p id=x class=w>WORDS</p>", 64, 16)]
    [TestCase("<p id=x class=w style='box-sizing:border-box;padding:0 30px'>WORDS</p>", 112, 16)]
    [TestCase("<p id=x class=w style='white-space:nowrap'>WORDS</p>", 32, 16)]
    [TestCase("<span id=x style='display:inline-block;padding:0 3.3px'>ab cd</span>", 32, 16, TestName = "{m}(a shrunk box does not wrap its text)")]
    [TestCase("<p class=w><a id=x>WORDS</a></p>", 64, 16)]
    // Inline children sit inside the rows of the text.
    [TestCase("<p id=x class=w>WORDS <a>ab</a></p>", 64, 32)]
    [TestCase("<p id=x class=w>WORDS<img></p>", 64, 32)]
    [TestCase("<p id=x class=w>ab <a>cd</a> <a>ef</a></p>", 80, 48)]
    // Block children come after them.
    [TestCase("<div id=x class=w>WORDS<p>ab</p></div>", 96, 32)]
    [TestCase("<div id=x class=w>WORDS<b>ab</b><p>ab</p></div>", 96, 48)]
    [TestCase("<div id=x class=w>WORDS<b style='float:left'>ab</b></div>", 96, 32)]
    // The lines of every paragraph are counted before they are rounded up to rows.
    [TestCase("<p id=x>ab<br>cd</p>", 48, 32)]
    [TestCase("<div id=x>ab<p>cd</p>ef</div>", 80, 32)]
    [TestCase("<pre id=x>a\nb\nc\nd</pre>", 80, 16)]
    [TestCase("<div id=x>ab<span style='display:contents'><br>cd</span></div>", 48, 32)]
    // An aspect ratio gives way to text that is taller.
    [TestCase("<div id=x class=w style='aspect-ratio:4'>WORDS</div>", 64, 50)]
    [TestCase("<div id=x class=w style='aspect-ratio:2'>WORDS</div>", 100, 100)]
    [TestCase("<button id=x>Save</button>", 32, 16)]
    public async Task ABoxIsAsTallAsItsText(string markup, double height, double withoutMeasurer)
    {
        await HeightIs(markup, height);
        await HeightIs(markup, withoutMeasurer, measured: false);
    }

    /// <summary>A flex or grid container keeps its one own row, whatever text it holds itself. The text of its items counts.</summary>
    [TestCase("<div id=x class=w style='display:flex'>WORDS<i></i></div>", 32)]
    [TestCase("<div id=x class=w style='display:flex;flex-wrap:wrap'>WORDS<i></i></div>", 32)]
    [TestCase("<div id=x class=w style='display:flex'>ab<p>cd</p></div>", 48)]
    [TestCase("<div id=x class=w style='display:flex;flex-direction:column'>WORDS<p>ab</p></div>", 48)]
    [TestCase("<div id=x class=w style='display:grid;grid-template-columns:1fr'>WORDS<p>ab</p></div>", 48)]
    [TestCase("<div class=w style='display:flex'><p style='flex:0 0 100px'>WORDS</p><p id=x>ab</p></div>", 112, TestName = "{m}(an item is stretched to the text beside it)")]
    [TestCase("<div class=w style='display:flex;flex-direction:column;height:160px'>WORDS<p id=x style='flex:1'>ab</p></div>", 144, TestName = "{m}(an item grows into the rest of a column)")]
    public async Task AFlexOrGridContainerKeepsItsOneOwnRow(string markup, double height) => await HeightIs(markup, height);

    [TestCase("<img id=x alt='text'>")]
    [TestCase("<input id=x value='text'>")]
    [TestCase("<textarea id=x>text</textarea>")]
    [TestCase("<canvas id=x>text</canvas>")]
    [TestCase("<svg><text id=x>text</text></svg>")]
    [TestCase("<p id=x></p>")]
    [TestCase("<p id=x> \n </p>")]
    public async Task ABoxWithoutTextKeepsItsRow(string markup)
    {
        await HeightIs(markup, 16);
        await HeightIs(markup, 16, measured: false);
    }

    /// <summary>Boxes nest and do not overlap, and a hit test answers the box that a rectangle says is there.</summary>
    [Test]
    public async Task AHitTestAndTheBoxesAgree()
    {
        await using var browser = NewBrowser();
        var page = await PageWithAsync(browser, "<div id=a class=w>WORDS<b id=b>ab</b><p id=c>WORDS <a id=d>cd</a></p></div><p id=e class=w>WORDS</p><p id=f>ab</p>");
        (await page.EvaluateAsync<string>("""
            [...'abcdef'].map(id => { const r = document.getElementById(id).getBoundingClientRect(); return id + ':' + r.top + '-' + r.bottom; }).join(' ')
            """)).Should().Be("a:32-160 b:48-80 c:80-144 d:96-128 e:160-224 f:224-256");

        // Down the left edge, the last box in tree order that covers a point is the one hit there.
        (await page.EvaluateAsync<string>("""
            (() => {
              const boxes = [...'abcdef'].map(id => document.getElementById(id)), wrong = [];
              for (let y = 36; y < 256; y += 8) {
                const hit = document.elementFromPoint(1, y);
                const expected = boxes.filter(e => { const r = e.getBoundingClientRect(); return r.top <= y && y < r.bottom; }).at(-1);
                if (hit !== expected) wrong.push(y + ':' + hit?.id + '/' + expected?.id);
              }
              return wrong.join();
            })()
            """)).Should().BeEmpty();
        page.Errors.Should().BeEmpty();
    }

    /// <summary>The document is as tall as its text, which bounds the scroll offset and is what an element is revealed in.</summary>
    [Test]
    public async Task ThePageScrollsAsFarAsItsText()
    {
        await using var browser = NewBrowser();
        var page = await PageWithAsync(browser, string.Concat(Enumerable.Range(0, 20).Select(i => $"<p id=p{i} class=w>WORDS</p>")));

        // 20 paragraphs of 64px below the rows of html and body, less the 600px of the viewport.
        (await page.EvaluateAsync<string>("[document.documentElement.scrollHeight, (scrollTo(0, 1e9), scrollY)].join()")).Should().Be("1312,712");
        (await page.EvaluateAsync<string>("""
            ['start', 'center', 'end'].map(block => { p10.scrollIntoView({ block }); const r = p10.getBoundingClientRect(); return r.top + '-' + r.bottom; }).join()
            """)).Should().Be("0-64,268-332,536-600");
        (await page.EvaluateAsync<string>("(p19.scrollIntoView(), [scrollY, p19.getBoundingClientRect().bottom, document.elementFromPoint(1, 599).id].join())"))
            .Should().Be("712,600,p19");

        // The offset is clamped again when the text gets shorter.
        (await page.EvaluateAsync<string>("(() => { for (const p of document.querySelectorAll('p')) p.textContent = 'ab'; return [document.documentElement.scrollHeight, p19.getBoundingClientRect().bottom, scrollY].join(); })()"))
            .Should().Be("672,600,72");
        page.Errors.Should().BeEmpty();
    }

    /// <summary>A change of the text, its font or the width it wraps at is in the next read of the same turn.</summary>
    [TestCase("x.textContent = 'ab'", 32)]
    [TestCase("x.style.fontSize = '32px'", 112)]
    [TestCase("x.parentNode.style.width = '100px'", 112)]
    public async Task AChangeIsInTheNextRead(string change, double height)
    {
        await using var browser = NewBrowser();
        var page = await PageWithAsync(browser, "<div class=w><p id=x>WORDS</p></div>");
        (await page.EvaluateAsync<string>($"(() => {{ const before = x.offsetHeight; {change}; return before + ' ' + x.offsetHeight; }})()"))
            .Should().Be($"64 {height}");
        page.Errors.Should().BeEmpty();
    }

    // The height of #x.
    private static async Task HeightIs(string markup, double height, bool measured = true)
    {
        await using var browser = NewBrowser(measured);
        var page = await PageWithAsync(browser, markup);
        (await page.EvaluateAsync<double>("document.getElementById('x').getBoundingClientRect().height")).Should().Be(height);
        page.Errors.Should().BeEmpty();
    }

    private static global::Jint.Browser.Browser NewBrowser(bool measured = true)
        => new(new BrowserOptions { Viewport = new Viewport(800, 600), TextMeasurer = measured ? new FixedTextMeasurer() : null });

    private static async Task<Page> PageWithAsync(global::Jint.Browser.Browser browser, string markup)
    {
        var page = await browser.NewPageAsync();
        await page.SetContentAsync(Reset + markup.Replace("WORDS", Words, StringComparison.Ordinal));
        return page;
    }
}
