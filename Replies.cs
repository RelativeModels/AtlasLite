using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

partial class Atlas
{
    RichTextBox Prose(string line,int heading=0)
    {
        var p=new Paragraph { Margin=new Thickness(0) };
        int start=0;
        foreach(Match m in Regex.Matches(line,@"\*\*[^*]+\*\*|__[^_]+__|\*[^*]+\*|`[^`]+`|~~[^~]+~~"))
        {
            if(m.Index>start) p.Inlines.Add(new Run(line.Substring(start,m.Index-start)));
            string part=m.Value;
            if(part.StartsWith("`")) p.Inlines.Add(new Run(part.Trim('`')) { FontFamily=new FontFamily("Consolas"), Background=ColorOf("Bubble") });
            else if(part.StartsWith("~~")) p.Inlines.Add(new Run(part.Trim('~')) { TextDecorations=TextDecorations.Strikethrough });
            else if(part.StartsWith("**") || part.StartsWith("__")) p.Inlines.Add(new Bold(new Run(part.Substring(2,part.Length-4))));
            else p.Inlines.Add(new Italic(new Run(part.Trim('*'))));
            start=m.Index+m.Length;
        }
        if(start<line.Length) p.Inlines.Add(new Run(line.Substring(start)));
        var doc=new FlowDocument(p) { PagePadding=new Thickness(0), FontFamily=window.FontFamily,
            FontSize=opt.Size*(heading==1?1.55:heading==2?1.28:heading>0?1.08:1),
            FontWeight=heading>0?FontWeights.SemiBold:FontWeights.Normal, Foreground=ColorOf("Ink") };
        return new RichTextBox(doc) { Background=Brushes.Transparent, IsReadOnly=true, IsDocumentEnabled=false, BorderThickness=new Thickness(0),
            Padding=new Thickness(0), VerticalScrollBarVisibility=ScrollBarVisibility.Disabled, IsUndoEnabled=false };
    }
    void Markdown(StackPanel block,string text)
    {
        string[] lines=text.Replace("\r","").Split('\n');
        string[] Cells(string line)=>line.Trim().Trim('|').Split('|').Select(c=>c.Trim()).ToArray();
        for(int i=0;i<lines.Length;i++)
        {
            string line=lines[i].Trim();
            if(line=="") continue;
            FrameworkElement item;
            if(line.StartsWith("```"))
            {
                int start=++i;
                while(i<lines.Length && !lines[i].TrimStart().StartsWith("```")) i++;
                string source=string.Join("\n",lines.Skip(start).Take(i-start));
                var code=Plain(source); code.TextWrapping=TextWrapping.NoWrap; code.FontFamily=new FontFamily("Consolas");
                code.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;
                var box=new StackPanel();
                box.Children.Add(Line(Label(line.Length>3?line.Substring(3):"Code",true,12),Icon("\uE8C8","Copy",()=>Copy(source))));
                box.Children.Add(code);
                item=new Border { Background=ColorOf("Panel"), CornerRadius=new CornerRadius(12), Padding=new Thickness(12), Child=box };
            }
            else if(line.Contains("|") && i+1<lines.Length && lines[i+1].Contains("|") && Cells(lines[i+1]).All(c=>Regex.IsMatch(c,@"^:?-{2,}:?$")))
            {
                var grid=new Grid();
                var sep=Cells(lines[i+1]);
                foreach(var col in sep) grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star), MinWidth=112 });
                int header=i;
                while(i<lines.Length && lines[i].Contains("|"))
                {
                    if(i==header+1) { i++; continue; }
                    int row=grid.RowDefinitions.Count;
                    grid.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
                    var cells=Cells(lines[i++]);
                    for(int c=0;c<sep.Length;c++)
                    {
                        var content=Prose(c<cells.Length?cells[c]:"");
                        content.Document.TextAlignment=sep[c].EndsWith(":")?(sep[c].StartsWith(":")?TextAlignment.Center:TextAlignment.Right):TextAlignment.Left;
                        if(row==0) content.Document.FontWeight=FontWeights.SemiBold;
                        var cell=new Border { Child=content, Padding=new Thickness(8,6,8,6), Background=ColorOf(row==0?"Bubble":row%2==0?"Panel":"Base"),
                            BorderThickness=new Thickness(0,0,0,1), BorderBrush=ColorOf("Line") };
                        Grid.SetRow(cell,row); Grid.SetColumn(cell,c); grid.Children.Add(cell);
                    }
                }
                i--;
                var viewer=new ScrollViewer { Content=grid, HorizontalScrollBarVisibility=ScrollBarVisibility.Auto, VerticalScrollBarVisibility=ScrollBarVisibility.Disabled };
                grid.Width=Math.Max(sep.Length*112,window.ActualWidth-96);
                viewer.SizeChanged+=(_,e)=>grid.Width=Math.Max(sep.Length*112,viewer.ActualWidth);
                item=viewer;
            }
            else if(Regex.IsMatch(line,@"^(-{3,}|\*{3,}|_{3,})$")) item=new Border { Height=1, Background=ColorOf("Line") };
            else
            {
                var h=Regex.Match(line,@"^#{1,6}(?= )");
                if(h.Success) line=line.Substring(h.Length+1);
                if(line.StartsWith(">")) item=new Border { BorderBrush=ColorOf("Muted"), BorderThickness=new Thickness(3,0,0,0),
                    Padding=new Thickness(9,0,0,0), Child=Prose(line.Substring(1).Trim()) };
                else item=Prose(Regex.Replace(line,@"^[-*+] ","•  "),h.Length);
            }
            item.Margin=new Thickness(0,0,0,8); block.Children.Add(item);
        }
    }
}
