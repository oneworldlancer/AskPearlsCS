using System.Net;
using System.Net.Mail;
using AskPearlsCS_LAUNCH.Models;
namespace AskPearlsCS_LAUNCH.Services;
public sealed class SubscriberNotifier(IConfiguration config, ILogger<SubscriberNotifier> logger) {
    public async Task NotifyAsync(EarlyAccessSubscriber subscriber, int count, int capacity) {
        var settings = config.GetSection("EarlyAccess:Notifications");
        if (!settings.GetValue<bool>("Enabled")) return;
        try {
            using var mail = new MailMessage(settings["From"]!, settings["To"]!);
            mail.Subject = $"AskPearls: New early access subscriber ({count} actual)";
            mail.Body = $"Email: {subscriber.Email}\nCountry: {subscriber.Country ?? "Unknown"} ({subscriber.CountryCode})\nUTC: {subscriber.SubmittedAtUtc:O}\nConsent: {subscriber.Consent}\nActual subscribers: {count}\nFounding places remaining: {Math.Max(0, capacity - count)}";
            using var smtp = new SmtpClient(settings["Host"]!, settings.GetValue<int>("Port", 587)) {
                EnableSsl = true, UseDefaultCredentials = false,
                Credentials = new NetworkCredential(settings["Username"], settings["Password"])
            };
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await smtp.SendMailAsync(mail, timeout.Token);
        } catch (Exception ex) {
            logger.LogWarning(ex, "Subscriber notification failed for registration {RegistrationId}; registration remains saved.", subscriber.Id);
        }
    }
}
