namespace AccountsLambda.Types
{
    public class BaseResults<T>
    {
        public bool IsSuccessful { get; set; }
        public T Result { get; set; }
        public PagedResults<T> Results { get; set; }
        public string ErrorMessage { get; set; }
    }
}
