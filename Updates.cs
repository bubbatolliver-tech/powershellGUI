using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PowerShellGuiApp {
 internal sealed class GitHubRelease {
  const string Repo = "bubbatolliver-tech/powershellGUI";
  internal const string Endpoint = "https://api.github.com/repos/" + Repo + "/releases/latest";
  internal static readonly Version Installed = typeof(Dashboard).Assembly.GetName().Version;
  internal readonly string Tag, Url;
  internal readonly Version Number;

  [DataContract]
  sealed class Metadata {
   [DataMember(Name="tag_name", IsRequired=true)] public string Tag {get;set;}
   [DataMember(Name="draft", IsRequired=true)] public bool Draft {get;set;}
   [DataMember(Name="prerelease", IsRequired=true)] public bool Preview {get;set;}
  }

  GitHubRelease(string tag, Version version) {
   Tag = tag;
   Number = new Version(version.Major, version.Minor, Math.Max(0,version.Build), Math.Max(0,version.Revision));
   // Never launch a URL or asset supplied by the API.
   Url = "https://github.com/" + Repo + "/releases/tag/" + tag;
  }

  internal static GitHubRelease Parse(Stream json) {
   var metadata = (Metadata)new DataContractJsonSerializer(typeof(Metadata)).ReadObject(json);
   Version number;
   if (metadata == null || metadata.Draft || metadata.Preview || metadata.Tag == null ||
       !Regex.IsMatch(metadata.Tag, @"\Av[0-9]{1,5}(\.[0-9]{1,5}){1,3}\z") ||
       !Version.TryParse(metadata.Tag.Substring(1), out number))
    throw new InvalidDataException("Expected a stable version tag.");
   return new GitHubRelease(metadata.Tag, number);
  }

  internal sealed class LimitedException : Exception {}
  internal static async Task<GitHubRelease> Latest(CancellationToken token) {
   using (var handler = new HttpClientHandler {
    AllowAutoRedirect=false, UseCookies=false, UseDefaultCredentials=false,
    SslProtocols=System.Security.Authentication.SslProtocols.Tls12
   })
   using (var client = new HttpClient(handler)) {
    client.Timeout = TimeSpan.FromSeconds(10);
    client.MaxResponseContentBufferSize = 512 * 1024;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("powershellGUI-UpdateCheck");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    using (var response = await client.GetAsync(Endpoint, token).ConfigureAwait(false)) {
     if ((int)response.StatusCode == 403 || (int)response.StatusCode == 429)
      throw new LimitedException();
     if (!response.IsSuccessStatusCode)
      throw new HttpRequestException("GitHub release unavailable.");
     using (var json = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
      return Parse(json);
    }
   }
  }
 }

 public partial class Dashboard {
  readonly CancellationTokenSource updateLifetime = new CancellationTokenSource();
  // Proxy discovery can block before GetAsync returns a task.
  internal Func<CancellationToken, Task<GitHubRelease>> FetchRelease =
    token => Task.Run(() => GitHubRelease.Latest(token), token);
  internal Action<string> VisitRelease = url => Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
  string releaseUrl;

  internal static bool StartupEnabled(string file) {
   try { return File.Exists(file) && File.ReadAllText(file).Trim() == "enabled"; }
   catch (IOException) { return false; }
   catch (UnauthorizedAccessException) { return false; }
  }

  void InitUpdates(bool usePrefs) {
   var file = Path.Combine(UserData.Root, "updates.txt");
   var automatic = Get<CheckBox>("AutoUpdates");
   automatic.IsChecked = usePrefs && StartupEnabled(file);
   automatic.Click += (o,e) => {
    if (!usePrefs) return;
    try {
     Directory.CreateDirectory(UserData.Root);
     File.WriteAllText(file, automatic.IsChecked == true ? "enabled" : "disabled");
    } catch (Exception) {
     automatic.IsChecked = StartupEnabled(file);
     MessageBox.Show(Win,"Could not save the startup setting. The previous setting is shown.","powershellGUI");
    }
   };
   Btn("CheckUpdates").Click += async (o,e) => await CheckForUpdates();
   Btn("OpenRelease").Click += (o,e) => {
    if (releaseUrl == null) return;
    try { VisitRelease(releaseUrl); }
    catch (Exception) { MessageBox.Show(Win,"Open this release in your browser:\n" + releaseUrl,"powershellGUI"); }
   };
   Win.Closed += (o,e) => updateLifetime.Cancel();
   Win.ContentRendered += CheckOnStartup;
  }

  internal async void CheckOnStartup(object sender, EventArgs e) {
   Win.ContentRendered -= CheckOnStartup;
   if (Get<CheckBox>("AutoUpdates").IsChecked == true) await CheckForUpdates();
  }

  internal async Task CheckForUpdates() {
   var button = Btn("CheckUpdates");
   if (!button.IsEnabled || updateLifetime.IsCancellationRequested) return;
   var status = Label("UpdateStatus");
   var open = Btn("OpenRelease");
   releaseUrl = null;
   open.Visibility = status.Visibility = Visibility.Collapsed;
   button.IsEnabled = false;
   button.Content = "Checking GitHub...";
   string message;
   try {
    var release = await FetchRelease(updateLifetime.Token);
    if (updateLifetime.IsCancellationRequested) return;
    if (release.Number > GitHubRelease.Installed) {
     releaseUrl = release.Url;
     open.Visibility = Visibility.Visible;
     message = release.Tag + " is available.";
    } else {
     message = release.Number == GitHubRelease.Installed ? "Up to date (" + release.Tag + ")." :
      "Your build is newer than " + release.Tag + ".";
    }
   } catch (OperationCanceledException) {
    message = "Check timed out. Try again.";
   } catch (GitHubRelease.LimitedException) {
    message = "GitHub limited this request. Try again later.";
   } catch (SerializationException) {
    message = "Invalid GitHub release data.";
   } catch (InvalidDataException) {
    message = "Invalid GitHub release data.";
   } catch (Exception) {
    message = "GitHub unavailable. Check your connection and retry.";
   } finally {
    button.Content = "Check for updates";
    button.IsEnabled = true;
   }
   if (updateLifetime.IsCancellationRequested) return;
   status.Text = message;
   status.Visibility = Visibility.Visible;
  }
 }
}
