using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Infrastructure.Notifications.EmailSender.Models
{
    public class EmailMessage
    {
        public string To { get; set; }
        public string Subject { get; set; }
        public string Body { get; set; }
        public bool IsHtml { get; set; } = false;
        public List<EmailAttachment> Attachments { get; set; } = new List<EmailAttachment>();
        public string TemplatePath { get; set; }
        public Dictionary<string, string> Variables { get; set; }
    }

    public class EmailAttachment
    {
        public string FileName { get; set; }
        public byte[] Content { get; set; }
        public string ContentType { get; set; }
    }

    public enum EmailType
    {
        Welcome,
        PasswordReset,
        VerifyEmail
    }
}
