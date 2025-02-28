using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.JournalPostingFeatures
{
    public interface IJournalPostService
    {
        Task<JournalPostResponse> PostJournal(JournalPostModel model, AppUser user, string token);

    }
}
