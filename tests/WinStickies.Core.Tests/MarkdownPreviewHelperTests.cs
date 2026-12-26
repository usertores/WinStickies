using WinStickies.Core.Services;

namespace WinStickies.Core.Tests;

public sealed class MarkdownPreviewHelperTests
{
    [Theory]
    [InlineData("**Notas**", "Notas")]
    [InlineData("__Negrita__", "Negrita")]
    [InlineData("*Cursiva*", "Cursiva")]
    [InlineData("_Cursiva_", "Cursiva")]
    [InlineData("~~Tachado~~", "Tachado")]
    [InlineData("`codigo`", "codigo")]
    [InlineData("***Negrita y cursiva***", "Negrita y cursiva")]
    [InlineData("<u>text</u>", "text")]
    [InlineData("<mark>hi</mark>", "hi")]
    [InlineData("<mark data-color=\"#fef08a\" style=\"background-color: #fef08a\">resaltado</mark>", "resaltado")]
    [InlineData("<span style=\"color: rgb(225, 29, 72)\">rojo</span>", "rojo")]
    [InlineData("Hola<br>mundo", "Hola mundo")]
    [InlineData("Hola<br/>mundo", "Hola mundo")]
    [InlineData("<img src=\"https://attachments.local/a.png\" width=\"50%\" />", "")]
    [InlineData("A &amp; B &lt; C &gt; D &quot;E&quot; &#39;F&#39;&nbsp;G", "A & B < C > D \"E\" 'F' G")]
    [InlineData("&lt;script&gt;alert(1)&lt;/script&gt;", "<script>alert(1)</script>")]
    [InlineData("### Título H3", "Título H3")]
    [InlineData("> Cita destacada", "Cita destacada")]
    [InlineData("> - [x] **Tarea completada**", "Tarea completada")]
    [InlineData("- [ ] Comprar pan", "Comprar pan")]
    [InlineData("- Elemento de lista", "Elemento de lista")]
    [InlineData("1. Primer paso", "Primer paso")]
    [InlineData("![Diagrama](https://attachments.local/d.png)", "Diagrama")]
    [InlineData("![](https://attachments.local/d.png)", "")]
    [InlineData("Ver [documentación](https://example.com/docs)", "Ver documentación")]
    [InlineData("Ver [**GitHub**](https://github.com)", "Ver GitHub")]
    [InlineData("Notas**", "Notas")]
    [InlineData("**Sin cerrar", "Sin cerrar")]
    [InlineData("~~Sin cerrar", "Sin cerrar")]
    [InlineData("`Sin cerrar", "Sin cerrar")]
    [InlineData("2 * 3 = 6", "2 * 3 = 6")]
    public void StripMarkdownLine_CleansMarkdownAndHtmlSafely(string input, string expected)
    {
        Assert.Equal(expected, MarkdownPreviewHelper.StripMarkdownLine(input));
    }

    [Theory]
    [InlineData("snake_case", "snake_case")]
    [InlineData("my_snake_case_var", "my_snake_case_var")]
    [InlineData("use snake_case and _italics_ together", "use snake_case and italics together")]
    [InlineData("_italic with snake_case inside_", "italic with snake_case inside")]
    [InlineData("foo_bar and baz_qux", "foo_bar and baz_qux")]
    [InlineData("var foo_bar_ = _baz_qux;", "var foo_bar_ = _baz_qux;")]
    [InlineData("foo__bar__baz", "foo__bar__baz")]
    public void StripMarkdownLine_PreservesSnakeCaseIdentifiers(string input, string expected)
    {
        Assert.Equal(expected, MarkdownPreviewHelper.StripMarkdownLine(input));
    }

    [Theory]
    [InlineData(@"\*literal\*", "*literal*")]
    [InlineData(@"\_subrayado\_", "_subrayado_")]
    [InlineData(@"\# no es título", "# no es título")]
    [InlineData(@"\[etiqueta\](url)", "[etiqueta](url)")]
    [InlineData(@"a \\ b", @"a \ b")]
    [InlineData(@"C:\Users\demo\notes.md", @"C:\Users\demo\notes.md")]
    public void StripMarkdownLine_UnescapesMarkdownBackslashEscapes(string input, string expected)
    {
        Assert.Equal(expected, MarkdownPreviewHelper.StripMarkdownLine(input));
    }

    [Fact]
    public void LatexBlockDelimiters_StayOutOfTitlesAndPreviews()
    {
        const string md = "$$\nE = mc^2\n$$\n\nEnergy";

        Assert.Equal("E = mc^2", MarkdownPreviewHelper.DeriveTitle(md));
        Assert.Equal("E = mc^2\nEnergy", MarkdownPreviewHelper.StripMarkdown(md));
        Assert.Equal("Energy", MarkdownPreviewHelper.ExtractPreview(md, "E = mc^2"));
    }

    [Fact]
    public void StripMarkdown_CleansMultiLineDocument()
    {
        var md = """
            # **Plan de lanzamiento**

            - [ ] Revisar `my_snake_case` y <u>detalles</u>
            - Abrir <mark style="background: #ff0">ticket</mark> &amp; cerrar PR
            """;

        var stripped = MarkdownPreviewHelper.StripMarkdown(md);

        Assert.Equal("Plan de lanzamiento\nRevisar my_snake_case y detalles\nAbrir ticket & cerrar PR", stripped);
    }

    [Theory]
    [InlineData(null, "New note")]
    [InlineData("", "New note")]
    [InlineData("   \r\n\t  ", "New note")]
    [InlineData("![](https://attachments.local/a.png)", "New note")]
    [InlineData("**Notas**", "Notas")]
    [InlineData("<u>text</u>", "text")]
    [InlineData("<mark>hi</mark>", "hi")]
    [InlineData("# my_snake_case_module", "my_snake_case_module")]
    [InlineData("![](https://attachments.local/a.png)\n## Segunda línea", "Segunda línea")]
    public void DeriveTitle_ReturnsCleanFirstLineOrDefault(string? markdown, string expected)
    {
        Assert.Equal(expected, MarkdownPreviewHelper.DeriveTitle(markdown));
    }

    [Fact]
    public void DeriveTitle_TruncatesToMaxLengthWithEllipsis()
    {
        var longLine = "# Esta es una línea muy larga que supera claramente los cincuenta y dos caracteres";

        var title = MarkdownPreviewHelper.DeriveTitle(longLine, maxLength: 52);

        Assert.True(title.Length <= 52);
        Assert.EndsWith("…", title);
        Assert.StartsWith("Esta es una línea muy larga", title);
    }

    [Fact]
    public void IsAutoDerivedTitle_RecognizesDefaultCurrentAndLegacyBuggyTitles()
    {
        // Null / whitespace / current and legacy default titles
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle(null, "**Notas**"));
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("   ", "**Notas**"));
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("New note", "**Notas**"));
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("new note", "**Notas**"));
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("Nueva nota", "**Notas**"));
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("nueva nota", "**Notas**"));

        // Current clean derivation (case-insensitive)
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("Notas", "**Notas**"));
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("notas", "**Notas**"));

        // Legacy StickyNoteWindow bug: TrimStart('#', '-', '*', '>', ' ') left trailing **
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("Notas**", "**Notas**"));
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("<u>Notas</u>", "<u>Notas</u>"));
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("codigo`", "`codigo`"));

        // Legacy StickyNoteWindow 42-char truncation
        var longMd = "Esta es una nota con una primera línea bastante larga para probar truncado";
        var legacySticky42 = longMd[..42] + "…";
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle(legacySticky42, longMd));

        // Legacy HubWindow 60-char truncation and mangled snake_case
        var legacyHub60 = longMd[..60].TrimEnd() + "…";
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle(legacyHub60, longMd));
        Assert.True(MarkdownPreviewHelper.IsAutoDerivedTitle("mysnakecase", "my_snake_case"));
    }

    [Fact]
    public void IsAutoDerivedTitle_PreservesRealCustomTitles()
    {
        Assert.False(MarkdownPreviewHelper.IsAutoDerivedTitle("Mi título", "**Notas**"));
        Assert.False(MarkdownPreviewHelper.IsAutoDerivedTitle("Notas (copia)", "**Notas**"));
        Assert.False(MarkdownPreviewHelper.IsAutoDerivedTitle("Notas (copia)", "Notas"));
        Assert.False(MarkdownPreviewHelper.IsAutoDerivedTitle("Custom title", ""));
    }

    [Fact]
    public void ExtractPreview_StripsHtmlTagsEntitiesAndPreservesSnakeCase()
    {
        var md = """
            **Notas**
            <u>Subrayado</u> &amp; <mark data-color="#ff0">resaltado</mark>
            Revisar `my_snake_case_fn`
            """;

        var preview = MarkdownPreviewHelper.ExtractPreview(md, title: "Notas");

        Assert.DoesNotContain("<u>", preview);
        Assert.DoesNotContain("<mark", preview);
        Assert.DoesNotContain("&amp;", preview);
        Assert.DoesNotContain("**", preview);
        Assert.Equal("Subrayado & resaltado · Revisar my_snake_case_fn", preview);
    }

    [Fact]
    public void ExtractPreview_DoesNotRepeatTruncatedTitleWithUnicodeOrAsciiEllipsis()
    {
        var firstLine = "Esta es una primera línea muy larga que supera el límite del título automático";
        var md = $"{firstLine}\nSegunda línea real del cuerpo";

        var truncatedUnicode = MarkdownPreviewHelper.DeriveTitle(md, maxLength: 52);
        var previewUnicode = MarkdownPreviewHelper.ExtractPreview(md, title: truncatedUnicode);
        Assert.Equal("Segunda línea real del cuerpo", previewUnicode);

        var truncatedAscii = firstLine[..40] + "...";
        var previewAscii = MarkdownPreviewHelper.ExtractPreview(md, title: truncatedAscii);
        Assert.Equal("Segunda línea real del cuerpo", previewAscii);

        // Single-line note with truncated title should report no additional content
        var singleLinePreview = MarkdownPreviewHelper.ExtractPreview(firstLine, title: truncatedUnicode);
        Assert.Equal("No additional content", singleLinePreview);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \r\n\t  ")]
    public void ExtractPreview_EmptyMarkdown_ReturnsEmptyNoteLabel(string? markdown)
    {
        Assert.Equal("Empty note", MarkdownPreviewHelper.ExtractPreview(markdown));
    }

    [Fact]
    public void ExtractPreview_DoesNotFalselySkipLongerFirstLineWhenTitleIsNotTruncated()
    {
        var md = "Notas importantes del sprint\nOtra línea";

        var preview = MarkdownPreviewHelper.ExtractPreview(md, title: "Notas");

        Assert.Equal("Notas importantes del sprint · Otra línea", preview);
    }

    [Fact]
    public void ExtractPreview_RendersHtmlImgTagAsImagePlaceholder()
    {
        var md = """
            Título
            <img src="https://attachments.local/pic.png" alt="foto" width="50%" />
            """;

        var preview = MarkdownPreviewHelper.ExtractPreview(md, title: "Título");

        Assert.Equal("[Image]", preview);
    }

    [Fact]
    public void ExtractPreview_JoinsTasksAndBulletsWithoutDoubleBulletSeparator()
    {
        var md = """
            Sprint actual
            Resumen rápido
            - [ ] Revisar PR
            - [x] Publicar release
            """;

        var preview = MarkdownPreviewHelper.ExtractPreview(md, title: "Sprint actual");

        Assert.DoesNotContain("· •", preview);
        Assert.Equal("Resumen rápido · ☐ Revisar PR · ☑ Publicar release", preview);

        var bulletMd = """
            Lista
            • Primer punto
            • Segundo punto
            - Tercer punto
            """;

        var bulletPreview = MarkdownPreviewHelper.ExtractPreview(bulletMd, title: "Lista");

        Assert.DoesNotContain("· •", bulletPreview);
        Assert.Equal("Primer punto · Segundo punto · Tercer punto", bulletPreview);
    }

    [Fact]
    public void EmptyLinesStoredAsHtml_AreSkippedInTitleAndPreview()
    {
        const string markdown = "<p style=\"font-size: 9px\"></p>\n\nTitle line\n\n<p></p>\n\nBody line";

        var title = MarkdownPreviewHelper.DeriveTitle(markdown);

        Assert.Equal("Title line", title);
        Assert.Equal("Body line", MarkdownPreviewHelper.ExtractPreview(markdown, title));
    }

    [Fact]
    public void LineLayoutMarkers_AreNotShownInTitleAndPreview()
    {
        const string markdown = "## <span data-line=\"text-align: center\"></span>Title line\n\n<span data-line=\"text-align: right; line-height: 2\"></span>Body line";

        var title = MarkdownPreviewHelper.DeriveTitle(markdown);

        Assert.Equal("Title line", title);
        Assert.Equal("Body line", MarkdownPreviewHelper.ExtractPreview(markdown, title));
    }
}
