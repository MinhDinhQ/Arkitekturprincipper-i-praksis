namespace ConsoleSearch
{
    class Program
    {
        static void Main(string[] args)
        {
            new App(SearchLogicFactory.Create(args)).Run();
        }
    }
}
