using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RetailCore_Securities_Management.Infrastructure.Notifications.EmailSender.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Infrastructure.Notifications.EmailSender
{
    public class EmailService : IEmailService
    {
        private readonly EmailConfiguration _settings;
        private readonly ILogger<EmailService> _logger;
        private string _template { get; set; }

        public EmailService(IOptions<EmailConfiguration> settings, ILogger<EmailService> logger)
        {
            _settings = settings.Value;
            _logger = logger;
        }

        public async Task SendEmailAsync(string to, string subject, string body, bool isHtml = false)
        {
            var message = new EmailMessage
            {
                To = to,
                Subject = subject,
                Body = body,
                IsHtml = isHtml
            };

            await SendEmailAsync(message);
        }

        public async Task SendEmailAsync2(string to, string templatePath, Dictionary<string, string> variables, EmailType emailType, bool isHtml = false)
        {
            LoadTemplate(emailType);

            var message = new EmailMessage
            {
                To = to,
                Subject = "Kusala",
                //Body = body,
                IsHtml = isHtml,
                TemplatePath = _template,
                Variables = variables
            };

            await SendEmailAsync(message);
        }

        public async Task SendEmailAsync(EmailMessage message)
        {
            try
            {
                using var mailMessage = new MailMessage
                {
                    From = new MailAddress(_settings.From, _settings.Username),
                    Subject = message.Subject,
                    //Body = message.Body,
                    Body = message.IsHtml == true ? ReplaceTemplateVariables(message.TemplatePath, message.Variables) : message.Body,
                    IsBodyHtml = message.IsHtml
                };

                mailMessage.To.Add(message.To);

                foreach (var attachment in message.Attachments)
                {
                    using var ms = new MemoryStream(attachment.Content);
                    mailMessage.Attachments.Add(new Attachment(ms, attachment.FileName, attachment.ContentType));
                }

                using var smtpClient = new SmtpClient(_settings.SmtpServer, _settings.Port)
                {
                    Credentials = new System.Net.NetworkCredential(_settings.Username, _settings.Password)
                };

                await smtpClient.SendMailAsync(mailMessage);
                _logger.LogInformation("Email sent successfully to {recipient}", message.To);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send email to {recipient}", message.To);
                throw;
            }
        }

        private void LoadTemplate(EmailType emailType)
        {
            switch (emailType)
            {
                case EmailType.PasswordReset:
                    _template =
                        "";
                    break;
                case EmailType.Welcome:
                    _template =
                        "";
                    break;
                default:
                    break;
            }

        }

        private string ReplaceTemplateVariables(string template, Dictionary<string, string> variables)
        {
            var modifiedTemplate = template;
            foreach (var variable in variables)
            {
                modifiedTemplate = modifiedTemplate.Replace(
                    "{{" + variable.Key + "}}",
                    variable.Value
                );
            }
            return modifiedTemplate;
        }
    }
}
