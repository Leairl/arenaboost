using System.Net;
using System.Net.Mail;
using System.Threading.Channels;

namespace ArenaBoost.Server.Services;

public class EmailOptions
{
    // SMTP server (Resend, Postmark, Mailgun, SES and Gmail all offer one); empty = emails are only logged
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? User { get; set; }
    public string? Password { get; set; }
    // the sender, e.g. "ConquestCoaching <support@yourdomain.com>"
    public string From { get; set; } = "ConquestCoaching <no-reply@localhost>";
}

public record EmailMessage(string To, string Subject, string Text);

// emails wait here and are sent in the background, so a slow or broken mail server never holds up a page
public class EmailQueue
{
    private readonly Channel<EmailMessage> channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest });

    public void Enqueue(EmailMessage message) => channel.Writer.TryWrite(message);

    public IAsyncEnumerable<EmailMessage> ReadAll(CancellationToken ct) => channel.Reader.ReadAllAsync(ct);
}

public class EmailSender(EmailQueue queue, Microsoft.Extensions.Options.IOptions<EmailOptions> options,
    ILogger<EmailSender> logger) : BackgroundService
{
    private readonly EmailOptions opt = options.Value;

    public bool Configured => !string.IsNullOrWhiteSpace(opt.Host);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in queue.ReadAll(stoppingToken))
        {
            try
            {
                if (!Configured)
                {
                    // no mail server yet: write it to the log so it can still be followed in development
                    logger.LogInformation("Email (not sent, Email:Host is empty) to {To}: {Subject}\n{Text}",
                        message.To, message.Subject, message.Text);
                    continue;
                }
                using var client = new SmtpClient(opt.Host, opt.Port) { EnableSsl = true };
                if (!string.IsNullOrWhiteSpace(opt.User)) client.Credentials = new NetworkCredential(opt.User, opt.Password);
                using var mail = new MailMessage { From = new MailAddress(opt.From), Subject = message.Subject, Body = message.Text };
                mail.To.Add(message.To);
                await client.SendMailAsync(mail, stoppingToken);
                logger.LogInformation("Email sent to {To}: {Subject}", message.To, message.Subject);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Couldn't send email to {To}: {Subject}", message.To, message.Subject);
            }
        }
    }
}
