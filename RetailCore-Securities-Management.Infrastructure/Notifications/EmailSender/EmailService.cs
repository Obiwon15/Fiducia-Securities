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
                        "\r\n<table\r\n  cellspacing=\"0\"\r\n  cellpadding=\"0\"\r\n  style=\"\r\n    background-color: #f8f4f3;\r\n    border: 1px solid #eee;\r\n    width: 100%;\r\n    padding: 20px;\r\n  \"\r\n>\r\n  <tbody>\r\n    <tr>\r\n      <td>\r\n        <div\r\n          style=\"\r\n            background-color: #fff;\r\n            border: 1px solid #eee;\r\n            border-radius: 20px;\r\n            box-shadow: 0px 9px 12px #654c1a27;\r\n            box-sizing: border-box;\r\n            font-family: Lato, Helvetica, 'Helvetica Neue', Arial, 'sans-serif';\r\n            margin: auto;\r\n            max-width: 600px;\r\n            overflow: hidden;\r\n            width: 600px;\r\n          \"\r\n        >\r\n          <div style=\"border-top: 10px solid #c65936; border-radius: 20px\">\r\n            <div style=\"padding: 50px 40px 0\">\r\n              <div style=\"margin-bottom: 60px\">\r\n                <img\r\n                  src=\"https://kusala.com.ng/images/01fac1566ba94564480a.svg\"\r\n                  width=\"180\"\r\n                  height=\"auto\"\r\n                  alt=\"logo\"\r\n                />\r\n              </div>\r\n              <h4\r\n                style=\"\r\n                  color: #c65936;\r\n                  font-weight: normal;\r\n                  font-size: 18px;\r\n                  margin: 0;\r\n                  margin-bottom: 20px;\r\n                \"\r\n              >\r\n                Hi {{name}},\r\n              </h4>\r\n              <h2\r\n                style=\"\r\n                  color: #c65936;\r\n                  font-size: 36px;\r\n                  margin: 0;\r\n                  margin-bottom: 40px;\r\n                \"\r\n              >\r\n                Forgot Password!\r\n              </h2>\r\n              <p\r\n                style=\"\r\n                  font-size: 18px;\r\n                  margin: 0;\r\n                  margin-bottom: 40px;\r\n                  line-height: 22px;\r\n                \"\r\n              >\r\n                You want to reset your password? Click below to proceed.\r\n              </p>\r\n            </div>\r\n\r\n            <div style=\"padding: 0 40px 50px\">\r\n              <div style=\"text-align: left\">\r\n                <p\r\n                style=\"\r\n                  font-size: 14px;\r\n                  margin: 0;\r\n                  line-height: 22px;\r\n                \"\r\n              >\r\n                If you didn't initiate the request, please <b>ignore this mail</b>.\r\n              </p>\r\n                <a\r\n                  href=\"{{reset_password_url}}\"\r\n                  style=\"\r\n                    border: none;\r\n                    color: #fff;\r\n                    cursor: pointer;\r\n                    display: inline-block;\r\n                    font-size: 16px;\r\n                    text-decoration: none;\r\n                    padding: 12px 24px;\r\n                    background-color: #c65936;\r\n                    margin: 35px 0;\r\n                    border-radius: 6px;\r\n                  \"\r\n                >\r\n                  Proceed to Reset Password\r\n                </a>\r\n              </div>\r\n\r\n              <p\r\n                style=\"\r\n                  font-size: 14px;\r\n                  margin: 0;\r\n                  margin-bottom: 30px;\r\n                  line-height: 22px;\r\n                \"\r\n              >\r\n                If you're looking for immediate help, take a look at our help\r\n                documentation and view our latest updates in our blog.\r\n              </p>\r\n              <p style=\"font-size: 14px; margin: 0; line-height: 22px\">\r\n                Thank you,\r\n              </p>\r\n              <p style=\"font-size: 14px; margin: 0; line-height: 22px\">\r\n                Team\r\n                <span style=\"color: #c65936\">Kusala</span>\r\n              </p>\r\n            </div>\r\n          </div>\r\n        </div>\r\n      </td>\r\n    </tr>\r\n  </tbody>\r\n</table>\r\n";
                    break;
                case EmailType.Welcome:
                    _template = "\r\n<table\r\n  cellspacing=\"0\"\r\n  cellpadding=\"0\"\r\n  style=\"\r\n    background-color: #f8f4f3;\r\n    border: 1px solid #eee;\r\n    width: 100%;\r\n    padding: 20px;\r\n  \"\r\n>\r\n  <tbody>\r\n    <tr>\r\n      <td>\r\n        <div\r\n          style=\"\r\n            background-color: #fff;\r\n            border: 1px solid #eee;\r\n            border-radius: 20px;\r\n            box-shadow: 0px 9px 12px #654c1a27;\r\n            box-sizing: border-box;\r\n            font-family: Lato, Helvetica, 'Helvetica Neue', Arial, 'sans-serif';\r\n            margin: auto;\r\n            max-width: 600px;\r\n            overflow: hidden;\r\n            width: 600px;\r\n          \"\r\n        >\r\n          <div style=\"border-top: 10px solid #c65936; border-radius: 20px\">\r\n            <div style=\"padding: 50px 40px 0\">\r\n              <div style=\"margin-bottom: 60px\">\r\n                <img\r\n                  src=\"https://kusala.com.ng/images/01fac1566ba94564480a.svg\"\r\n                  width=\"180\"\r\n                  height=\"auto\"\r\n                  alt=\"logo\"\r\n                />\r\n              </div>\r\n              <h4\r\n                style=\"\r\n                  color: #c65936;\r\n                  font-weight: normal;\r\n                  font-size: 18px;\r\n                  margin: 0;\r\n                  margin-bottom: 20px;\r\n                \"\r\n              >\r\n                Hi {{name}},\r\n              </h4>\r\n              <h2\r\n                style=\"\r\n                  color: #c65936;\r\n                  font-size: 36px;\r\n                  margin: 0;\r\n                  margin-bottom: 40px;\r\n                \"\r\n              >\r\n                Welcome\r\n              </h2>\r\n              <p\r\n                style=\"\r\n                  font-size: 18px;\r\n                  margin: 0;\r\n                  margin-bottom: 40px;\r\n                  line-height: 22px;\r\n                \"\r\n              >\r\n              Invitation to {{organization}} on Kusala. Welcome to Kusala, \r\n              click on the proceed button below to continue with your registration.\r\n              </p>\r\n            </div>\r\n\r\n            <div style=\"padding: 0 40px 50px\">\r\n              <div style=\"text-align: left\">\r\n                <p\r\n                style=\"\r\n                  font-size: 14px;\r\n                  margin: 0;\r\n                  line-height: 22px;\r\n                \"\r\n              >\r\n                If you didn't initiate the request, please <b>ignore this mail</b>.\r\n              </p>\r\n                <a\r\n                  href=\"{{verification_url}}\"\r\n                  style=\"\r\n                    border: none;\r\n                    color: #fff;\r\n                    cursor: pointer;\r\n                    display: inline-block;\r\n                    font-size: 16px;\r\n                    text-decoration: none;\r\n                    padding: 12px 24px;\r\n                    background-color: #c65936;\r\n                    margin: 35px 0;\r\n                    border-radius: 6px;\r\n                  \"\r\n                >\r\n                  Proceed with Registration\r\n                </a>\r\n              </div>\r\n\r\n              <p\r\n                style=\"\r\n                  font-size: 14px;\r\n                  margin: 0;\r\n                  margin-bottom: 30px;\r\n                  line-height: 22px;\r\n                \"\r\n              >\r\n                If you're looking for immediate help, take a look at our help\r\n                documentation and view our latest updates in our blog.\r\n              </p>\r\n              <p style=\"font-size: 14px; margin: 0; line-height: 22px\">\r\n                Thank you,\r\n              </p>\r\n              <p style=\"font-size: 14px; margin: 0; line-height: 22px\">\r\n                Team\r\n                <span style=\"color: #c65936\">Kusala</span>\r\n              </p>\r\n            </div>\r\n          </div>\r\n        </div>\r\n      </td>\r\n    </tr>\r\n  </tbody>\r\n</table>\r\n";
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
