using System.Net;
using System.Text;

namespace ArenaBoost.Server.Services;

// one email's content, rendered both as styled HTML and as plain text (for mail apps that don't show HTML).
// Everything passed in is plain text and is HTML-encoded here, so names and messages people typed can't inject markup.
public sealed class EmailContent
{
    public required string Greeting { get; init; }          // "Hi Alex,"
    public required string Heading { get; init; }           // big line at the top of the card
    public List<string> Paragraphs { get; init; } = [];
    public string? Quote { get; init; }                     // a ticket message, shown in a box
    public string? QuoteBy { get; init; }
    public string? ButtonLabel { get; init; }
    public string? ButtonUrl { get; init; }
    public string? Footnote { get; init; }                  // small print under the button

    public EmailMessage To(string address, string subject, string site) => new(address, subject, Text(), Html(subject, site));

    public string Text()
    {
        var sb = new StringBuilder();
        sb.Append(Greeting).Append("\n\n");
        foreach (var p in Paragraphs) sb.Append(p).Append("\n\n");
        if (Quote is not null)
        {
            if (QuoteBy is not null) sb.Append(QuoteBy).Append(" wrote:\n");
            foreach (var line in Quote.Split('\n')) sb.Append("> ").Append(line).Append('\n');
            sb.Append('\n');
        }
        if (ButtonUrl is not null) sb.Append(ButtonLabel).Append(": ").Append(ButtonUrl).Append("\n\n");
        if (Footnote is not null) sb.Append(Footnote).Append("\n\n");
        sb.Append("— ConquestCoaching");
        return sb.ToString();
    }

    // Email clients ignore most CSS in <style>, so everything that matters is inline, laid out with tables.
    // The picture and fonts come from the site (public/email). Apps that block them (Gmail never loads fonts)
    // show the name as text and use Arial. Outlook gets no fonts: it would fall back to Times New Roman.
    public string Html(string subject, string site)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        static string Lines(string s) => E(s).Replace("\r\n", "\n").Replace("\n", "<br>");
        const string font = "font-family:Barlow,'Segoe UI',Arial,sans-serif;font-weight:500";
        const string text = $"margin:0 0 16px;{font};font-size:16px;line-height:25px;color:#d6d0c3";
        const string small = $"{font};font-size:13px;line-height:20px;color:#a49d8d";
        var files = E(site) + "/email";

        var body = new StringBuilder();
        body.Append($"<p style=\"{text}\">{E(Greeting)}</p>");
        foreach (var p in Paragraphs)
            body.Append($"<p style=\"{text}\">{Lines(p)}</p>");
        if (Quote is not null)
        {
            body.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:4px 0 20px\"><tr>"
                + "<td bgcolor=\"#1e1d1c\" style=\"background-color:#1e1d1c;border-radius:8px;padding:16px 18px\">");
            if (QuoteBy is not null)
                body.Append($"<div style=\"{font};font-size:14px;line-height:22px;font-weight:700;color:#ffd36b;margin-bottom:4px\">{E(QuoteBy)}</div>");
            body.Append($"<div style=\"{font};font-size:16px;line-height:25px;color:#ffffff\">{Lines(Quote)}</div></td></tr></table>");
        }
        if (ButtonUrl is not null)
        {
            var url = E(ButtonUrl);
            body.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:8px 0 22px\"><tr>"
                + "<td align=\"center\" bgcolor=\"#f0b93f\" style=\"border-radius:8px;background-color:#f0b93f;background-image:linear-gradient(#ffdf90,#f0b93f)\">"
                + $"<a href=\"{url}\" target=\"_blank\" style=\"display:inline-block;padding:14px 28px;{font};font-size:16px;line-height:20px;font-weight:700;color:#1b1203;text-decoration:none\">{E(ButtonLabel ?? "Open")}</a></td></tr></table>");
        }
        if (Footnote is not null)
            body.Append($"<p style=\"margin:0 0 16px;{font};font-size:14px;line-height:22px;color:#a49d8d\">{Lines(Footnote)}</p>");
        if (ButtonUrl is not null)
            body.Append($"<p style=\"margin:0;{small}\">Button not working? Paste this link into your browser:<br>"
                + $"<a href=\"{E(ButtonUrl)}\" style=\"color:#ffd36b;word-break:break-all\">{E(ButtonUrl)}</a></p>");

        // hidden preview line that inboxes show next to the subject
        var preview = E(Paragraphs.FirstOrDefault() ?? Heading);

        return $$"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <meta name="color-scheme" content="dark"><meta name="supported-color-schemes" content="dark">
            <title>{{E(subject)}}</title>
            <!--[if !mso]><!--><style>
            @font-face{font-family:Poppins;font-weight:800;src:url({{files}}/poppins-latin-800.woff2) format('woff2')}
            @font-face{font-family:Barlow;font-weight:500;src:url({{files}}/barlow-latin-500.woff2) format('woff2')}
            @font-face{font-family:Barlow;font-weight:700;src:url({{files}}/barlow-latin-700.woff2) format('woff2')}
            </style><!--<![endif]--></head>
            <body style="margin:0;padding:0;background-color:#0c0c0e">
            <div style="display:none;max-height:0;overflow:hidden;opacity:0">{{preview}}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" bgcolor="#0c0c0e" style="background-color:#0c0c0e">
            <tr><td align="center" style="padding:0 0 32px">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px;text-align:left">
                <tr><td><img src="{{files}}/champion.jpg" alt="ConquestCoaching" width="560" style="display:block;width:100%;height:auto;border:0;font-family:Arial,sans-serif;font-size:22px;font-weight:bold;color:#ffd36b"></td></tr>
                <tr><td style="padding:28px 28px 26px">
                  <h1 style="margin:0 0 18px;font-family:Poppins,'Segoe UI',Arial,sans-serif;font-size:32px;line-height:38px;font-weight:800;letter-spacing:-.02em;word-spacing:.1em;color:#ffffff">{{E(Heading)}}</h1>
                  {{body}}
                </td></tr>
                <tr><td style="padding:18px 28px 0;border-top:1px solid #34302a;{{small}}">
                  You're getting this because you have an account with ConquestCoaching.
                </td></tr>
              </table>
            </td></tr></table>
            </body></html>
            """;
    }
}
