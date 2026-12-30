using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

internal static class InteropTest
{
    [DllImport("spotcore.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int spot_search(
        [In] ushort[] names, UIntPtr n, [In] uint[] offsets, UIntPtr no,
        [In] ushort[] query, UIntPtr nq, [Out] uint[] ids, UIntPtr ni);
    [DllImport("spotcore.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int spot_search_apps(
        [In] ushort[] names, UIntPtr n, [In] uint[] offsets, UIntPtr no,
        [In] byte[] applications, UIntPtr na, [In] ushort[] query, UIntPtr nq,
        [Out] uint[] ids, UIntPtr ni);
    [DllImport("spotcore.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int blood_last_trap_code();

    static ushort[] Units(string s) {
        return s.Select(c => (ushort)c).ToArray();
    }

    static int Search(ushort[] names, uint[] offsets, ushort[] query, uint[] ids) {
        return spot_search(names, (UIntPtr) names.Length, offsets, (UIntPtr) offsets.Length,
                           query, (UIntPtr) query.Length, ids, (UIntPtr) ids.Length);
    }

    static int SearchApps(ushort[] names, uint[] offsets, byte[] apps, ushort[] query, uint[] ids) {
        return spot_search_apps(names, (UIntPtr) names.Length, offsets, (UIntPtr) offsets.Length,
                                apps, (UIntPtr) apps.Length, query, (UIntPtr) query.Length,
                                ids, (UIntPtr) ids.Length);
    }

    static void Check(bool truth) {
        if (!truth || blood_last_trap_code() != 0) throw new Exception("Error/trap " + blood_last_trap_code());
    }
    static void Main() {
        var ids = new uint[10];
        var small = Units("друг.txtгород.txtгород.xls");
        var offsets = new uint[]{0,8,17,26};
        var q = Units("город");
        Check(Search(small, offsets, q, ids) == 2 && ids[0] == 1 && ids[1] == 2);
        Check(Search(small, offsets, Units("др"), ids) == 1 && ids[0] == 0);
        Check(Search(small, offsets, Units("xyz"), ids) == 0);
        Check(Search(small, offsets, new ushort[0], ids) == 0);
        Check(Search(small, offsets, q, new uint[0]) == 0);
        Check(Search(new ushort[0], new uint[]{0}, q, ids) == 0);
        var programs = Units("lumenlumen.lnklumen.exelumen.pdflumen.pdf.exe");
        var starts = new uint[]{0,5,14,23,32,45};
        var flags = new byte[]{0,1,2,0,2};
        var appQuery = Units("lumen");
        Check(Search(programs, starts, appQuery, ids) == 5 && ids[0] == 0);
        Check(SearchApps(programs, starts, new byte[0], appQuery, ids) == 5 && ids[0] == 0);
        Check(SearchApps(programs, starts, flags, appQuery, ids) == 5 &&
              ids.Take(5).SequenceEqual(new uint[]{2,1,0,3,4}));
        Check(SearchApps(programs, starts, flags, Units("lumen.pdf"), ids) == 2 && ids[0] == 3);
        Check(SearchApps(programs, starts, new byte[1], appQuery, ids) == 0);
        Parallel.For(0,200,(i) => {
            var outIds = new uint[2];
            Check(Search(small, offsets, q, outIds) == 2 && outIds[0] == 1 && outIds[1] == 2);
            Check(SearchApps(programs, starts, flags, appQuery, outIds) == 2 && outIds[0] == 2 && outIds[1] == 1);
        });
        Console.WriteLine("C# P/Invoke and parallel call checks passed.");
        const int n = 100000;
        var files = Enumerable.Range(0,n).Select(i => i % 2 == 0 ? "отчёт о выручке " + i + ".xlsx" : "file-name-test-" + i + ".txt").ToArray();
        files[n-1] = "file-name-test-99999.exe";
        var input = Units(String.Concat(files));
        var index = new uint[n+1];
        for(int i = 0; i < n; ++i) index[i+1] = index[i] + (uint)files[i].Length;
        var labels = new byte[n];
        labels[n-1] = 2;
        var limited = new uint[51];
        Check(SearchApps(input, index, labels, Units("fi"), limited) == 51 && limited[0] == n-1);
        foreach (var word in new[]{"fi", "test", "отчёт", "отчёт 418", "mismatch", "ftt"}) {
            var raw = Units(word);
            var results = Search(input,index,raw,ids);
            var time = Stopwatch.StartNew();
            for(int j=0; j<15; ++j) Check(Search(input,index,raw,ids)==results);
            time.Stop();
            Console.WriteLine("n={0}, K={1}, q={2}, count={3}, avg.ms={4:0.00}", n, ids.Length, word, results, time.Elapsed.TotalMilliseconds/15);
        }
    }
}
