using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;

partial class Atlas
{
    class Attachment
    {
        public string Name, Text, Image;
        public BitmapImage Preview;
    }
    void Chips()
    {
        var chips=Find<WrapPanel>("Files"); chips.Children.Clear();
        foreach(var f in files)
        {
            var row=Row();
            if(f.Preview!=null) row.Children.Add(new Image { Source=f.Preview, Width=32, Height=32 });
            var label=Label(f.Name,false,12); label.MaxWidth=200; row.Children.Add(label);
            row.Children.Add(Icon("\uE711","Remove attachment",()=>{ files.Remove(f); Chips(); }));
            chips.Children.Add(new Border { Child=row, Padding=new Thickness(6,4,2,4), CornerRadius=new CornerRadius(8),
                Margin=new Thickness(0,0,6,6), Background=ColorOf("Bubble") });
        }
        Update();
    }
    void Attach(string[] paths)
    {
        foreach(string path in paths)
        {
            try { files.Add(ReadFile(path)); }
            catch(Exception e) { MessageBox.Show(window,Path.GetFileName(path)+"\n"+e.Message,"Atlas"); }
        }
        Chips(); draft.Focus();
    }
    static Attachment ReadFile(string path)
    {
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(new FileInfo(path).Length>24000000) throw new IOException("Choose a file smaller than 24 MB.");
        var f=new Attachment { Name=Path.GetFileName(path) };
        using(var stream=File.OpenRead(path))
        {
            switch(ext)
            {
                case ".jpeg": case ".jpg": case ".png": case ".bmp": case ".webp": case ".heic": case ".gif": case ".tif": case ".tiff":
                    var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
                    int w=frame.PixelWidth,h=frame.PixelHeight;
                    if((long)w*h>100000000) throw new IOException("Please resize this image first.");
                    stream.Position=0;
                    var img=new BitmapImage();
                    img.BeginInit(); img.StreamSource=stream; img.CacheOption=BitmapCacheOption.OnLoad;
                    if(w>=h) img.DecodePixelWidth=Math.Min(w,1600); else img.DecodePixelHeight=Math.Min(h,1600);
                    img.EndInit(); img.Freeze(); f.Preview=img;
                    var encoder=new JpegBitmapEncoder { QualityLevel=82 };
                    encoder.Frames.Add(BitmapFrame.Create(img));
                    using(var output=new MemoryStream()) { encoder.Save(output); f.Image=Convert.ToBase64String(output.ToArray()); }
                    return f;
                case ".pdf": f.Text=ReadPdf(stream); break;
                case ".docx": case ".xlsx": f.Text=ReadOffice(stream,ext==".docx"); break;
                case ".rtf":
                    var doc=new FlowDocument();
                    var range=new TextRange(doc.ContentStart,doc.ContentEnd);
                    range.Load(stream,DataFormats.Rtf); f.Text=range.Text; break;
                case ".doc": throw new IOException("Save this document as DOCX or PDF first.");
                default:
                    using(var reader=new StreamReader(stream,new UTF8Encoding(false,true))) f.Text=reader.ReadToEnd();
                    if(f.Text.Contains("\0")) throw new IOException("Unsupported file type.");
                    break;
            }
        }
        if(string.IsNullOrWhiteSpace(f.Text)) throw new IOException("No readable text. Scanned PDFs need OCR first.");
        if(Encoding.UTF8.GetByteCount(f.Text)>2000000) throw new IOException("Split the file into smaller documents under 2 MB of text.");
        return f;
    }
    static string ReadPdf(Stream s)
    {
        var result=new StringBuilder();
        using(var pdf=UglyToad.PdfPig.PdfDocument.Open(s))
        foreach(var page in pdf.GetPages())
        {
            result.AppendLine(UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page));
            if(result.Length>2000000) throw new IOException("Choose a smaller PDF.");
        }
        return result.ToString();
    }
    static string ReadOffice(Stream s,bool word)
    {
        using(var zip=new ZipArchive(s,ZipArchiveMode.Read))
        {
            if(zip.Entries.Sum(x=>x.Length)>90000000) throw new IOException("Choose a smaller document.");
            XDocument Load(ZipArchiveEntry entry)
            {
                if(entry==null) throw new InvalidDataException("Invalid document.");
                using(var input=entry.Open())
                using(var reader=XmlReader.Create(input,new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=24000000 }))
                    return XDocument.Load(reader);
            }
            string TextOf(XElement x)=>string.Concat(x.Descendants().Where(t=>t.Name.LocalName=="t").Select(t=>t.Value));
            if(word) return string.Join("\n",Load(zip.GetEntry("word/document.xml")).Descendants().Where(t=>t.Name.LocalName=="p").Select(TextOf));
            var shared=zip.GetEntry("xl/sharedStrings.xml");
            var strings=shared==null?new string[0]:Load(shared).Descendants().Where(x=>x.Name.LocalName=="si").Select(TextOf).ToArray();
            var result=new StringBuilder();
            foreach(var entry in zip.Entries.Where(x=>Regex.IsMatch(x.FullName,@"^xl/worksheets/sheet\d+\.xml$")))
            {
                result.AppendLine(entry.Name);
                foreach(var row in Load(entry).Descendants().Where(x=>x.Name.LocalName=="row"))
                {
                    foreach(var cell in row.Elements().Where(x=>x.Name.LocalName=="c"))
                    {
                        string value=cell.Elements().FirstOrDefault(x=>x.Name.LocalName=="v")?.Value??TextOf(cell);
                        if((string)cell.Attribute("t")=="s" && int.TryParse(value,out int i) && i>=0 && i<strings.Length) value=strings[i];
                        result.Append((string)cell.Attribute("r")).Append('=').Append(value).Append('\t');
                        if(result.Length>2000000) throw new IOException("Choose a smaller worksheet.");
                    }
                    result.AppendLine();
                }
            }
            return result.ToString();
        }
    }
    static string Excerpt(string text,string question,int budget)
    {
        if(text.Length<=budget) return text;
        string[] Words(string s)=>Regex.Split(s.ToLowerInvariant(),@"\W+");
        var words=new HashSet<string>(Words(question).Where(x=>x.Length>2));
        int size=Math.Min(1000,budget);
        var chunks=Enumerable.Range(0,(text.Length+size-1)/size).Select(i=>new { i, part=text.Substring(i*size,Math.Min(size,text.Length-i*size)) });
        return string.Join("\n…\n",chunks.OrderByDescending(x=>Words(x.part).Distinct().Count(words.Contains)).Take(Math.Max(1,budget/1000)).OrderBy(x=>x.i).Select(x=>x.part));
    }
}
