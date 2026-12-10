using System;
using System.Collections.Generic;

namespace EMS.Application.DTOs
{
    public class PagedResult<T>
    {
        public IReadOnlyList<T> Items { get; set; } = Array.Empty<T>();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalPages => PageSize > 0
            ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize))
            : 1;
    }
}
