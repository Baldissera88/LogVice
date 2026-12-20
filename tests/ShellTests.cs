namespace LogVice.Tests
{
    using System;
    using System.IO;

    // The checks of the 3.x shell are gone with it. What other tests share stays here until LayoutTests takes it over.
    static partial class Program
    {
        static string Src(string name)
        {
            return File.ReadAllText(Path.Combine(RepoRoot(), "src", name));
        }

        static int Count(string text, string part)
        {
            int n = 0, i = 0;
            while ((i = text.IndexOf(part, i, StringComparison.Ordinal)) >= 0) { n++; i += part.Length; }
            return n;
        }
    }
}
