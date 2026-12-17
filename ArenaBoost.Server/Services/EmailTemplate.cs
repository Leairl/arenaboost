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

    public EmailMessage To(string address, string subject) => new(address, subject, Text(), Html(subject));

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

    // email clients ignore most CSS in <style>, so everything that matters is inline, laid out with tables
    public string Html(string subject)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        static string Lines(string s) => E(s).Replace("\r\n", "\n").Replace("\n", "<br>");
        const string font = "font-family:Inter,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";
        const string text = "#c9d1e0";

        var body = new StringBuilder();
        body.Append($"<p style=\"margin:0 0 16px;{font};font-size:15px;line-height:24px;color:{text}\">{E(Greeting)}</p>");
        foreach (var p in Paragraphs)
            body.Append($"<p style=\"margin:0 0 16px;{font};font-size:15px;line-height:24px;color:{text}\">{Lines(p)}</p>");
        if (Quote is not null)
        {
            body.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:4px 0 20px\"><tr>"
                + "<td style=\"border-left:3px solid #0090ff;background:#171b26;border-radius:0 8px 8px 0;padding:14px 16px\">");
            if (QuoteBy is not null)
                body.Append($"<div style=\"{font};font-size:12px;line-height:18px;font-weight:600;letter-spacing:.06em;text-transform:uppercase;color:#70b8ff;margin-bottom:6px\">{E(QuoteBy)}</div>");
            body.Append($"<div style=\"{font};font-size:15px;line-height:24px;color:#eef1f7\">{Lines(Quote)}</div></td></tr></table>");
        }
        if (ButtonUrl is not null)
        {
            var url = E(ButtonUrl);
            body.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:8px 0 20px\"><tr>"
                + $"<td style=\"border-radius:8px;background:#0090ff\"><a href=\"{url}\" target=\"_blank\" "
                + $"style=\"display:inline-block;padding:12px 24px;{font};font-size:15px;font-weight:600;color:#ffffff;text-decoration:none;border-radius:8px\">{E(ButtonLabel ?? "Open")}</a></td></tr></table>"
                + $"<p style=\"margin:0 0 16px;{font};font-size:12px;line-height:18px;color:#7b8499\">Button not working? Paste this link into your browser:<br>"
                + $"<a href=\"{url}\" style=\"color:#70b8ff;word-break:break-all\">{url}</a></p>");
        }
        if (Footnote is not null)
            body.Append($"<p style=\"margin:0;{font};font-size:13px;line-height:20px;color:#7b8499\">{Lines(Footnote)}</p>");

        // hidden preview line that inboxes show next to the subject
        var preview = E(Paragraphs.FirstOrDefault() ?? Heading);

        return $"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <meta name="color-scheme" content="dark"><meta name="supported-color-schemes" content="dark">
            <title>{E(subject)}</title></head>
            <body style="margin:0;padding:0;background:#0a0b10">
            <div style="display:none;max-height:0;overflow:hidden;opacity:0">{preview}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#0a0b10">
            <tr><td align="center" style="padding:32px 16px">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px">
                <tr><td style="padding:0 4px 18px;font-family:'Barlow Condensed','Arial Narrow',Arial,sans-serif;font-size:22px;font-weight:700;letter-spacing:.08em;text-transform:uppercase;color:#ffffff">
                  Conquest<span style="color:#0090ff">Coaching</span></td></tr>
                <tr><td style="background:#11131a;border:1px solid #232838;border-radius:14px;overflow:hidden">
                  <div style="height:4px;background:#0090ff;background-image:linear-gradient(90deg,#0090ff,#3e63dd)"></div>
                  <div style="padding:28px 28px 24px">
                    <h1 style="margin:0 0 18px;{font};font-size:22px;line-height:30px;font-weight:700;color:#ffffff">{E(Heading)}</h1>
                    {body}
                  </div>
                </td></tr>
                <tr><td style="padding:18px 4px 0;{font};font-size:12px;line-height:18px;color:#5d6578">
                  You're getting this because you have an account with ConquestCoaching.
                </td></tr>
              </table>
            </td></tr></table>
            </body></html>
            """;
    }
}
