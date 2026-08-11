using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Security.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Models;

namespace TuteClass.Infrastructure.ExternalServices.Email;

public sealed class SmtpEmailSender(
    IOptions<EmailOptions> options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    private readonly EmailOptions options = options.Value;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (message.To.Count == 0)
        {
            throw new InvalidOperationException("Email message must have at least one recipient.");
        }

        if (string.IsNullOrWhiteSpace(options.Host) || string.IsNullOrWhiteSpace(options.FromEmail))
        {
            logger.LogWarning(
                "Email sender is not configured. Subject {Subject} was not sent. HostConfigured={HostConfigured}, FromEmailConfigured={FromEmailConfigured}",
                message.Subject,
                !string.IsNullOrWhiteSpace(options.Host),
                !string.IsNullOrWhiteSpace(options.FromEmail));
            return;
        }

        using var mailMessage = CreateMailMessage(message);
        using var client = CreateSmtpClient();

        logger.LogInformation(
            "Sending email with subject {Subject} to {RecipientCount} recipient(s) via SMTP {Host}:{Port}. UseSsl={UseSsl}, UsernameConfigured={UsernameConfigured}, FromEmail={FromEmail}",
            message.Subject,
            message.To.Count,
            options.Host,
            options.Port,
            options.UseSsl,
            !string.IsNullOrWhiteSpace(options.Username),
            options.FromEmail);

        try
        {
            await client.SendMailAsync(mailMessage, cancellationToken);

            logger.LogInformation(
                "Email sent successfully. Subject {Subject}, RecipientCount={RecipientCount}, SmtpHost={Host}, SmtpPort={Port}",
                message.Subject,
                message.To.Count,
                options.Host,
                options.Port);
        }
        catch (SmtpException ex) when (ex.InnerException is SocketException socketException)
        {
            logger.LogError(
                ex,
                "SMTP network failure while sending subject {Subject}. Host={Host}, Port={Port}, UseSsl={UseSsl}, SmtpStatusCode={SmtpStatusCode}, SocketErrorCode={SocketErrorCode}, NativeErrorCode={NativeErrorCode}",
                message.Subject,
                options.Host,
                options.Port,
                options.UseSsl,
                ex.StatusCode,
                socketException.SocketErrorCode,
                socketException.NativeErrorCode);
            throw;
        }
        catch (SmtpException ex) when (ex.InnerException is AuthenticationException)
        {
            logger.LogError(
                ex,
                "SMTP TLS/authentication negotiation failure while sending subject {Subject}. Host={Host}, Port={Port}, UseSsl={UseSsl}, UsernameConfigured={UsernameConfigured}, SmtpStatusCode={SmtpStatusCode}",
                message.Subject,
                options.Host,
                options.Port,
                options.UseSsl,
                !string.IsNullOrWhiteSpace(options.Username),
                ex.StatusCode);
            throw;
        }
        catch (SmtpException ex)
        {
            logger.LogError(
                ex,
                "SMTP failure while sending subject {Subject}. Host={Host}, Port={Port}, UseSsl={UseSsl}, UsernameConfigured={UsernameConfigured}, SmtpStatusCode={SmtpStatusCode}",
                message.Subject,
                options.Host,
                options.Port,
                options.UseSsl,
                !string.IsNullOrWhiteSpace(options.Username),
                ex.StatusCode);
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                "SMTP send was canceled. Subject {Subject}, Host={Host}, Port={Port}",
                message.Subject,
                options.Host,
                options.Port);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Unexpected email send failure. Subject {Subject}, Host={Host}, Port={Port}, UseSsl={UseSsl}, UsernameConfigured={UsernameConfigured}",
                message.Subject,
                options.Host,
                options.Port,
                options.UseSsl,
                !string.IsNullOrWhiteSpace(options.Username));
            throw;
        }
    }

    private MailMessage CreateMailMessage(EmailMessage message)
    {
        var mailMessage = new MailMessage
        {
            From = CreateAddress(options.FromEmail, options.FromName),
            Subject = message.Subject,
            Body = message.HtmlBody,
            IsBodyHtml = true
        };

        foreach (var recipient in message.To)
        {
            mailMessage.To.Add(CreateAddress(recipient.Email, recipient.Name));
        }

        if (!string.IsNullOrWhiteSpace(message.TextBody))
        {
            mailMessage.AlternateViews.Add(
                AlternateView.CreateAlternateViewFromString(message.TextBody, null, "text/plain"));
        }

        return mailMessage;
    }

    private SmtpClient CreateSmtpClient()
    {
        var client = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = options.UseSsl
        };

        if (!string.IsNullOrWhiteSpace(options.Username))
        {
            client.Credentials = new NetworkCredential(options.Username, options.Password);
        }

        return client;
    }

    private static MailAddress CreateAddress(string email, string? name)
    {
        return string.IsNullOrWhiteSpace(name)
            ? new MailAddress(email)
            : new MailAddress(email, name);
    }
}
