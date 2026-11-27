namespace AccountsLambda.Types
{
    public class PagedResults<T>
    {
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalPages { get; set; }
        public long TotalItems { get; set; }
        public List<T> PagedItems { get; set; }
    }
}
