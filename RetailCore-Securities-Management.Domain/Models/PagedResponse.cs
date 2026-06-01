using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class PagedResponse<T>
    {
        public PagedResponse(string msg, T T, int count, int currentPage=1, int pageSize=20)
        {

            var pagecount = PageCount(count, pageSize);
            Results = T;
            Count = count;
            Next = currentPage + 1 > pagecount ? null : currentPage + 1;
            Previous = currentPage - 1 < 1 ? null : currentPage - 1;
        }

        // ✅ Overloaded constructor to include CSV
        public PagedResponse(string message, T content, int totalCount, int page, int pageSize, string csvContent, string downloadUrl)
            : this(message, content, totalCount, page, pageSize)
        {
            CsvContent = csvContent;
            DownloadUrl = downloadUrl;

        }


        // ✅ Overloaded constructor to include WAY summary (interest-bearing instruments endpoint)
        public PagedResponse(string message, T content, int totalCount, int page, int pageSize,
            string csvContent, string downloadUrl, WaySummary waySummary)
            : this(message, content, totalCount, page, pageSize, csvContent, downloadUrl)
        {
            WaySummary = waySummary;
        }

        public int? Next { get; set; } = 1;
        public int? Previous { get; set; } = 1;
        public int Count { get; set; }
        public T Results { get; set; }
        public string CsvContent { get; set; }
        public string DownloadUrl { get; set; }
        public WaySummary WaySummary { get; set; }

        private int PageCount(int total, int pageSize)
        {
            if (total == 0) return 0;

            int numberOfPages = (int)Math.Ceiling((decimal)total / pageSize);
            return numberOfPages;
        }

    }


    public static class IQueryableExtensions
    {
       
        public static IReadOnlyList<T> GetPaginatedReponseAsync<T>(this IQueryable<T> query, int pageNumber=1, int pageSize=20)
        {
            if (pageNumber < 1)
                pageNumber = 1;
            if (pageSize < 1)
                pageSize = 1;

            return
            query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize).ToList();
        }

        public static IQueryable<T> Paginate<T>(this IQueryable<T> query, int pageNumber=1, int pageSize=20)
        {
            if (pageNumber < 1)
                pageNumber = 1;
            if (pageSize < 1)
                pageSize = 1;

            int count = query.Count();
            if (pageNumber > count && count != 0)
                pageNumber = count;

            return
            query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize);
        }

        public static List<T> PaginatedList<T>(this IQueryable<T> query, int pageNumber=1, int pageSize=20)
        {
            if (pageNumber < 1)
                pageNumber = 1;
            if (pageSize < 1)
                pageSize = 1;

            return
            query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize).ToList();
        }
    }
}
