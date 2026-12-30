using System;
using System.IO;
using System.Linq;
using System.Threading;
using Lumen;
class Smoke {
    static readonly AutoResetEvent done = new AutoResetEvent(false);
    static volatile Snapshot latest;
    static void Check(bool success, string label) { if (!success) throw new Exception(label); Console.WriteLine("OK " + label); }
    static Snapshot Next() {
        Check(done.WaitOne(12000), "published");
        return latest;
    }
    static void Main() {
        var root=Path.GetFullPath("test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var nested=Directory.CreateDirectory(Path.Combine(root,"src")).FullName;
        var excluded=Directory.CreateDirectory(Path.Combine(root,"node_modules")).FullName;
        var blank=Path.Combine(root,"empty.txt");
        var hidden=Path.Combine(root,"hidden.txt");
        File.WriteAllText(hidden,"ignore");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        File.WriteAllBytes(blank,new byte[0]);
        File.WriteAllText(Path.Combine(excluded,"ignore.txt"),"ignore");
        var original=Path.Combine(nested,"ПрИвЕт.TXT");
        var bytes=Enumerable.Range(0,200000).Select(i => (byte)(i%127)).ToArray();
        File.WriteAllBytes(original,bytes);
        File.WriteAllBytes(Path.Combine(root,"copy.bak"),bytes);
        bytes[bytes.Length-1]++;
        File.WriteAllBytes(Path.Combine(root,"mismatch.bak"),bytes);
        File.WriteAllText(Path.Combine(root,"Spotlight.LNK"),"test");
        using (var cat=new Catalog(new[]{ nested,root,root })) {
            int partial=0;
            cat.Start((s,b)=>{if (b) {partial++;return;}latest=s;done.Set();},null);
            var snap=Next();
            Check(partial>0&&snap.Items.Length==6 && snap.Offsets.Length==7 && snap.Offsets[6]==snap.Names.Length, "root and filters");
            for (int i=0; i<snap.Items.Length; i++) {
                string name = new string(snap.Names,(int)snap.Offsets[i],(int)(snap.Offsets[i+1]-snap.Offsets[i]));
                if (name!=Path.GetFileName(snap.Items[i].Path).ToLowerInvariant()) throw new Exception("invariant");
            }
            Check(snap.Items.Any(e=>e.Name=="Spotlight"), "shortcut");
            Entry first=snap.Items.Single(e=>e.Path==original);
            var copies=Catalog.FindCopies(snap,first,CancellationToken.None);
            Check(copies.Length==1 && copies[0].Name=="copy.bak", "byte-exact duplicates");
            bool canceled=false;
            try { Catalog.FindCopies(snap,first,new CancellationToken(true)); }
            catch(OperationCanceledException) {canceled=true;}
            Check(canceled, "cancel");
            File.WriteAllText(Path.Combine(root,"newname.txt"),"watch");
            File.WriteAllText(Path.Combine(excluded,"still-ignored.txt"),"noop");
            Check(Next().Items.Length==7, "watch created");
            Directory.Move(nested,Path.Combine(root,"renamed"));
            var renamed=Next();
            Check(renamed.Items.Length==7 && renamed.Items.Any(e=>e.Path.EndsWith(@"renamed\ПрИвЕт.TXT")) && !renamed.Items.Any(e=>e.Path==original), "watch rename tree");
            File.Move(blank, Path.Combine(root,"renamed","empty.txt"));
            Check(Next().Items.Any(e=>e.Path.EndsWith(@"renamed\empty.txt")), "move");
            File.SetAttributes(Path.Combine(root,"renamed"),FileAttributes.Hidden);
            Check(Next().Items.Length==4, "hide tree");
            Check(snap.Items.Length==6 && snap.Items.Any(e=>e.Path==original),"old snapshot intact");
        }
    }
}
