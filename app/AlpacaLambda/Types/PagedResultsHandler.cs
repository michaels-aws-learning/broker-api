namespace AccountsLambda.Types
{
    public class PagedResultsHandler<T>
    {
        public List<List<T>> SplitList<T>(List<T> source, int size)
        {
            var result = new List<List<T>>();
            if (source.Count > size)
            {
                for (int i = 0; i < source.Count; i += size)
                {
                    result.Add(source.GetRange(i, Math.Min(size, source.Count - i)));
                }
            }
            else
            {
                result.Add(source);
            }

            return result;
        }
    }
}
