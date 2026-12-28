using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

class Atlas
{
    const string SmallModel = "llama3.2:1b";
    readonly HttpClient http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        BaseAddress = new Uri("http://127.0.0.1:11434/api/"),
        Timeout = Timeout.InfiniteTimeSpan
    };
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly List<object> history = new List<object>();
    readonly Window window;
    readonly Button send, setup, refresh, clear;
    readonly TextBlock status, headline, subtitle;
    readonly ComboBox models;
    readonly TextBox draft;
    readonly StackPanel messages, welcome;
    readonly ScrollViewer scroll;
    CancellationTokenSource active;
    bool connected;
    T Find<T>(string name) where T : class => window.FindName(name) as T ?? throw new Exception(name);
    bool Ready => models.SelectedItem != null;

    [STAThread]
    static int Main(string[] args)
    {
        var app = new Application();
        if (args.Contains("--self-test"))
        {
            try
            {
                var test = new Atlas();
                test.window.Loaded += async (_, e) =>
                {
                    try
                    {
                        await test.Scan();
                        if (test.models.Items.Count != 1) throw new Exception(test.status.Text);
                        test.draft.Text = "Hello";
                        await test.Chat();
                        if (test.history.Count != 2 || ((TextBox)test.messages.Children[3]).Text != "Hi!")
                            throw new Exception(test.status.Text);
                        test.Reset();
                        if (test.messages.Children.Count != 0 || test.history.Count != 0) throw new Exception("Reset failed");
                        app.Shutdown(0);
                    }
                    catch (Exception ex) { File.WriteAllText("test-error.txt", ex.ToString()); app.Shutdown(1); }
                };
                return app.Run(test.window);
            }
            catch (Exception ex) { File.WriteAllText("test-error.txt", ex.ToString()); return 1; }
        }
        var atlas = new Atlas();
        atlas.window.Loaded += async (_, e) => await atlas.Scan();
        return app.Run(atlas.window);
    }

    Atlas()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
            window = (Window)XamlReader.Load(stream);
        send = Find<Button>("Send");
        setup = Find<Button>("Setup");
        refresh = Find<Button>("Refresh");
        clear = Find<Button>("NewChat");
        status = Find<TextBlock>("Status");
        headline = Find<TextBlock>("Headline");
        subtitle = Find<TextBlock>("Subtitle");
        models = Find<ComboBox>("Models");
        draft = Find<TextBox>("Draft");
        messages = Find<StackPanel>("Messages");
        welcome = Find<StackPanel>("Welcome");
        scroll = Find<ScrollViewer>("Scroll");
        var hint = Find<TextBlock>("Hint");
        draft.TextChanged += (_, e) => hint.Visibility = draft.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        refresh.Click += async (_, e) => await Scan();
        send.Click += async (_, e) => { if (active != null) active.Cancel(); else await Chat(); };
        setup.Click += async (_, e) =>
        {
            if (connected) await Pull();
            else
            {
                try { Process.Start(new ProcessStartInfo("https://ollama.com/download/windows") { UseShellExecute = true }); }
                catch { status.Text = "Visit ollama.com/download/windows to install Ollama."; }
            }
        };
        clear.Click += (_, e) => Reset();
        window.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control && active == null) Reset();
            if (e.Key == Key.Escape && active != null) active.Cancel();
            if (draft.IsKeyboardFocusWithin && e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                await Chat();
            }
        };
        window.Closed += (_, e) => active?.Cancel();
    }

    void Reset()
    {
        messages.Children.Clear();
        history.Clear();
        draft.Clear();
        welcome.Visibility = Visibility.Visible;
        if (Ready) status.Text = "Enter to send   ·   Shift+Enter for a new line";
        draft.Focus();
    }

    void Busy(bool busy)
    {
        refresh.IsEnabled = clear.IsEnabled = models.IsEnabled = setup.IsEnabled = !busy;
        send.Content = busy ? "Stop" : "Send";
        send.IsEnabled = busy || Ready;
        if (!busy) { active.Dispose(); active = null; draft.Focus(); }
    }

    async Task Scan()
    {
        if (active != null) return;
        active = new CancellationTokenSource(5000);
        Busy(true);
        status.Text = "Looking for Ollama…";
        var previous = models.SelectedItem;
        models.Items.Clear();
        connected = false;
        try
        {
            using (var r = await http.GetAsync("tags", active.Token))
            {
                r.EnsureSuccessStatusCode();
                var data = json.Deserialize<Dictionary<string, object>[]>(json.Serialize(
                    json.Deserialize<Dictionary<string, object>>(await r.Content.ReadAsStringAsync())["models"]));
                foreach (var entry in data)
                {
                    string name = (string)entry["name"];
                    if (name.IndexOf("cloud", StringComparison.OrdinalIgnoreCase) < 0) models.Items.Add(name);
                }
                connected = true;
                if (models.Items.Count > 0)
                    models.SelectedItem = previous != null && models.Items.Contains(previous) ? previous : models.Items[0];
            }
        }
        catch (Exception) { models.Items.Clear(); }
        headline.Text = Ready ? "How can I help?" : connected ? "Choose your first model" : "Connect to Ollama";
        subtitle.Text = Ready ? "New chat or closing Atlas clears this conversation." :
            connected ? "Download Llama 3.2 1B (about 1.3 GB), or add a model in Ollama and refresh." :
            "Install and open Ollama on this PC, then click ↻ above.";
        setup.Content = connected ? "Download Llama 3.2 1B" : "Get Ollama for Windows";
        setup.Visibility = Ready ? Visibility.Collapsed : Visibility.Visible;
        if (!Ready) welcome.Visibility = Visibility.Visible;
        messages.Visibility = Ready ? Visibility.Visible : Visibility.Collapsed;
        if (Ready && messages.Children.Count > 0) welcome.Visibility = Visibility.Collapsed;
        status.Text = Ready ? "Enter to send   ·   Shift+Enter for a new line" :
            connected ? "No local models found." : "Ollama is unavailable. Open it and refresh.";
        Busy(false);
    }

    TextBox Add(string author, string text)
    {
        welcome.Visibility = Visibility.Collapsed;
        messages.Children.Add(new TextBlock { Text = author, FontWeight = FontWeights.SemiBold,
            Foreground = author == "Atlas" ? Brushes.Aquamarine : Brushes.LightGray, Margin = new Thickness(2,14,0,6) });
        var block = new TextBox { Text = text, IsReadOnly = true, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, Foreground = Brushes.WhiteSmoke, FontSize = 16,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,10) };
        messages.Children.Add(block);
        scroll.ScrollToEnd();
        return block;
    }

    async Task Stream(string path, object payload, Action<Dictionary<string,object>> receive)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Post, path))
        {
            request.Content = new StringContent(json.Serialize(payload), Encoding.UTF8, "application/json");
            using (var result = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, active.Token))
            using (var registration = active.Token.Register(result.Dispose))
            using (var reader = new StreamReader(await result.Content.ReadAsStreamAsync()))
            {
                string line;
                while ((line = await reader.ReadLineAsync()) != null)
                {
                    active.Token.ThrowIfCancellationRequested();
                    if (line.Length == 0) continue;
                    var item = json.Deserialize<Dictionary<string, object>>(line);
                    if (item.ContainsKey("error")) throw new Exception(item["error"].ToString());
                    result.EnsureSuccessStatusCode();
                    receive(item);
                    if (item.TryGetValue("done", out var done) && Equals(done,true)) return;
                    if (path == "pull" && Equals(item["status"], "success")) return;
                }
                throw new IOException("Ollama ended the connection early.");
            }
        }
    }

    async Task Pull()
    {
        active = new CancellationTokenSource(TimeSpan.FromHours(2));
        Busy(true);
        status.Text = "Starting download…";
        try
        {
            await Stream("pull", new { model = SmallModel, stream = true }, item =>
            {
                status.Text = (string)item["status"];
                if (item.ContainsKey("completed") && item.ContainsKey("total"))
                    status.Text += "  " + (Convert.ToDouble(item["completed"]) / Convert.ToDouble(item["total"])).ToString("P0");
            });
        }
        catch (Exception ex)
        {
            status.Text = active.IsCancellationRequested ? "Download stopped." : "Download failed. " + ex.Message;
            return;
        }
        finally { Busy(false); }
        await Scan();
    }

    async Task Chat()
    {
        string question = draft.Text.Trim();
        if (!Ready || active != null || question.Length == 0) return;
        var user = new { role = "user", content = question };
        active = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        Busy(true);
        draft.Clear();
        Add("You", question);
        var answer = Add("Atlas", "");
        status.Text = "Waiting for Ollama…";
        try
        {
            await Stream("chat", new { model = (string)models.SelectedItem, messages = history.Concat(new[] { user }).ToArray(),
                stream = true, options = new { num_predict = 2048 } }, item =>
            {
                var message = (Dictionary<string, object>)item["message"];
                var chunk = (string)message["content"];
                if (string.IsNullOrEmpty(chunk)) return;
                bool follow = scroll.ScrollableHeight - scroll.VerticalOffset < 45;
                answer.AppendText(chunk);
                status.Text = "Replying…";
                if (follow) scroll.ScrollToEnd();
            });
            if (answer.Text.Length == 0) throw new Exception("Empty reply. Try a different model.");
            history.Add(user);
            history.Add(new { role = "assistant", content = answer.Text });
            if (history.Count > 24) history.RemoveRange(0,2);
            status.Text = "Enter to send   ·   Shift+Enter for a new line";
        }
        catch (Exception ex)
        {
            status.Text = active.IsCancellationRequested ? "Reply stopped or timed out." : "Couldn’t finish. " + ex.Message;
            if (answer.Text.Length == 0) answer.Text = "(No reply)";
            if (draft.Text == "") draft.Text = question;
        }
        finally { Busy(false); }
    }
}
