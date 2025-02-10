using RetailCore_Securities_Management.Infrastructure.Notifications.EmailSender.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Infrastructure.Notifications.EmailSender
{
    public interface IEmailService
    {
        Task SendEmailAsync(EmailMessage message);
        Task SendEmailAsync(string to, string subject, string body, bool isHtml = false);
        Task SendEmailAsync2(string to, string templatePath, Dictionary<string, string> variables, EmailType emailType, bool isHtml = false);
    }
}
