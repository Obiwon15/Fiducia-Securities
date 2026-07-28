using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Util
{
    public static class GenericFilters<T> where T : BaseEntity
    {

        public static IQueryable<T> ApplyOwnerFilter(string filterBy, AppUser user, IQueryable<T> records)
        {
            if (!string.IsNullOrEmpty(filterBy))
            {
                switch (filterBy.Trim().ToLowerInvariant())
                {
                    case $"created_by_me":
                        records = records.Where(c => c.Created_By_Id == user.UserId);
                        break;

                    case $"created_by_my_branch":
                        records = records.Where(c => c.Created_By_Branch == user.Branch);
                        break;

                    case $"created_system_wide":
                        break;

                    case $"sent_to_me":
                        records = records.Where(c => c.Created_By_Branch == user.Branch && c.ApprovedOn == null);
                        break;

                    case $"approved_by_me":
                        records = records.Where(c => c.Approved_By_Id == user.UserId);
                        break;

                    case $"approved_by_my_branch":
                        records = records.Where(c => c.Approved_By_Branch_Id == user.Branch);
                        break;

                    case $"approved_system_wide":
                        break;
                }
            }

            return records;
        }
    }
}
