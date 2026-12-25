using ArenaBoost.Server.Services;

namespace ArenaBoost.Server.Tests;

public class EmailTemplateTests
{
    private const string Site = "https://example.test";

    private static readonly EmailContent Reply = new()
    {
        Greeting = "Hi <b>Sam</b>,",
        Heading = "About your refund request",
        Paragraphs = ["An admin looked at your refund request on ticket K7QX42MD and didn't approve it."],
        Quote = "Both sessions were completed.\n<script>alert(1)</script>",
        QuoteBy = "Their reply",
        ButtonLabel = "View your ticket",
        ButtonUrl = Site + "/track/abc?a=1&b=2",
        Footnote = "Questions? Message us on the ticket.",
    };

    [Fact]
    public void Shows_everything_and_encodes_what_people_typed()
    {
        var html = Reply.Html("About ticket K7QX42MD", Site);
        if (Environment.GetEnvironmentVariable("EMAIL_SAMPLE") is { Length: > 0 } path) File.WriteAllText(path, html);

        Assert.Contains("Hi &lt;b&gt;Sam&lt;/b&gt;,", html);
        Assert.Contains("Both sessions were completed.<br>&lt;script&gt;", html);
        Assert.DoesNotContain("<script", html);
        Assert.Contains("href=\"https://example.test/track/abc?a=1&amp;b=2\"", html);
        Assert.Contains("Their reply", html);
        Assert.Contains("Questions? Message us on the ticket.", html);
    }

    [Fact]
    public void Picture_comes_from_the_site_and_has_the_name_as_text()
    {
        var html = Reply.Html("Subject", Site);
        Assert.Contains("src=\"https://example.test/email/champion.jpg\" alt=\"ConquestCoaching\"", html);
        Assert.DoesNotContain("0090ff", html); // the old blue
    }
}
