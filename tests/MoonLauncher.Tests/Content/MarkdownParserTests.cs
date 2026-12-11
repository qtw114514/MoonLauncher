using MoonLauncher.Core.Content;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class MarkdownParserTests
    {
        [Fact]
        public void ParsesHeadingsListsQuotesCodeAndTables()
        {
            string md = "# Sodium\n\n"
                + "A **fast** rendering engine with `OpenGL` and [Modrinth](https://modrinth.com/mod/sodium).\n\n"
                + "## Features\n"
                + "- Higher *FPS* with `fabric_api`\n"
                + "- ~~Legacy~~ modern pipeline\n\n"
                + "1. Download\n"
                + "2. Install\n\n"
                + "> Works great with Iris\n\n"
                + "```\n-Xmx4G\n```\n\n"
                + "---\n\n"
                + "| Version | Status |\n"
                + "| --- | --- |\n"
                + "| 1.21 | Stable |\n";

            MarkdownDocument doc = MarkdownParser.Parse(md);

            Assert.Equal(9, doc.Blocks.Count);
            Assert.Equal(MarkdownBlockKind.Heading, doc.Blocks[0].Kind);
            Assert.Equal(1, doc.Blocks[0].HeadingLevel);
            Assert.Equal("Sodium", doc.Blocks[0].Inlines[0].Text);

            Assert.Equal(MarkdownBlockKind.Paragraph, doc.Blocks[1].Kind);
            Assert.Contains(doc.Blocks[1].Inlines, i => i.Kind == MarkdownInlineKind.Bold && i.Text == "fast");
            Assert.Contains(doc.Blocks[1].Inlines, i => i.Kind == MarkdownInlineKind.Code && i.Text == "OpenGL");
            Assert.Contains(doc.Blocks[1].Inlines, i => i.Kind == MarkdownInlineKind.Link && i.Text == "Modrinth" && i.Url == "https://modrinth.com/mod/sodium");

            Assert.Equal(MarkdownBlockKind.Heading, doc.Blocks[2].Kind);
            Assert.Equal(2, doc.Blocks[2].HeadingLevel);

            Assert.Equal(MarkdownBlockKind.BulletList, doc.Blocks[3].Kind);
            Assert.Equal(2, doc.Blocks[3].ListItems.Count);
            Assert.Contains(doc.Blocks[3].ListItems[0], i => i.Kind == MarkdownInlineKind.Code && i.Text == "fabric_api");
            Assert.Contains(doc.Blocks[3].ListItems[1], i => i.Kind == MarkdownInlineKind.Strikethrough && i.Text == "Legacy");

            Assert.Equal(MarkdownBlockKind.OrderedList, doc.Blocks[4].Kind);
            Assert.Equal(1, doc.Blocks[4].OrderedStart);
            Assert.Equal(2, doc.Blocks[4].ListItems.Count);

            Assert.Equal(MarkdownBlockKind.Blockquote, doc.Blocks[5].Kind);
            Assert.Equal("Works great with Iris", doc.Blocks[5].Inlines[0].Text);

            Assert.Equal(MarkdownBlockKind.CodeBlock, doc.Blocks[6].Kind);
            Assert.Equal("-Xmx4G", doc.Blocks[6].Code);

            Assert.Equal(MarkdownBlockKind.HorizontalRule, doc.Blocks[7].Kind);
            Assert.Equal(MarkdownBlockKind.Table, doc.Blocks[8].Kind);
        }

        [Fact]
        public void ParsesMarkdownTableBlock()
        {
            string md = "| Loader | Support |\n| --- | --- |\n| Fabric | Yes |\n| NeoForge | Yes |";

            MarkdownDocument doc = MarkdownParser.Parse(md);

            Assert.Single(doc.Blocks);
            Assert.Equal(MarkdownBlockKind.Table, doc.Blocks[0].Kind);
            Assert.Equal(3, doc.Blocks[0].TableRows.Count);
            Assert.Equal("Loader", doc.Blocks[0].TableRows[0][0][0].Text);
            Assert.Equal("NeoForge", doc.Blocks[0].TableRows[2][0][0].Text);
        }

        [Fact]
        public void NormalizesCurseForgeHtmlIntoStructuredMarkdown()
        {
            string html = "<h2>Iris Shaders</h2>"
                + "<p>Supports <strong>PBR</strong> &amp; <em>shadows</em>.</p>"
                + "<ul><li>Fast rendering</li><li><a href=\"https://irisshaders.dev\">Website</a></li></ul>"
                + "<p><img src=\"https://example.com/banner.png\" alt=\"banner\" /></p>";

            MarkdownDocument doc = MarkdownParser.Parse(html);

            Assert.Equal(3, doc.Blocks.Count);
            Assert.Equal(MarkdownBlockKind.Heading, doc.Blocks[0].Kind);
            Assert.Equal("Iris Shaders", doc.Blocks[0].Inlines[0].Text);
            Assert.Equal(MarkdownBlockKind.Paragraph, doc.Blocks[1].Kind);
            Assert.Contains(doc.Blocks[1].Inlines, i => i.Kind == MarkdownInlineKind.Bold && i.Text == "PBR");
            Assert.Contains(doc.Blocks[1].Inlines, i => i.Kind == MarkdownInlineKind.Text && i.Text.Contains("&"));
            Assert.Equal(MarkdownBlockKind.BulletList, doc.Blocks[2].Kind);
            Assert.Equal(2, doc.Blocks[2].ListItems.Count);
            Assert.Contains(doc.Blocks[2].ListItems[1], i => i.Kind == MarkdownInlineKind.Link && i.Url == "https://irisshaders.dev");
        }

        [Fact]
        public void StripsStandaloneImagesAndRejectsUnsafeLinks()
        {
            string md = "![banner](https://example.com/a.png)\n\n"
                + "[![Discord](https://example.com/badge.svg)](https://discord.gg/test) "
                + "[bad](javascript:alert(1))";

            MarkdownDocument doc = MarkdownParser.Parse(md);

            Assert.Single(doc.Blocks);
            Assert.Contains(doc.Blocks[0].Inlines, i => i.Kind == MarkdownInlineKind.Link && i.Text == "Discord" && i.Url == "https://discord.gg/test");
            Assert.DoesNotContain(doc.Blocks[0].Inlines, i => i.Kind == MarkdownInlineKind.Link && i.Url != null && i.Url.StartsWith("javascript:"));
        }

        [Fact]
        public void PreservesUnderscoresInsideIdentifiers()
        {
            MarkdownDocument doc = MarkdownParser.Parse("Use mod_id_value in config.");

            Assert.Single(doc.Blocks);
            Assert.Single(doc.Blocks[0].Inlines);
            Assert.Equal(MarkdownInlineKind.Text, doc.Blocks[0].Inlines[0].Kind);
            Assert.Equal("Use mod_id_value in config.", doc.Blocks[0].Inlines[0].Text);
        }
    }
}
