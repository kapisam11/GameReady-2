using System.Runtime.InteropServices;
using GameReady.Services;

namespace GameReady.Services;

public sealed record WindowsUpdateItem(string Title, string Kind, string Details, bool Downloaded);
public sealed record WindowsUpdateInstallReport(string Summary, bool RebootRequired, IReadOnlyList<string> Results);

/// <summary>
/// Uses the inbox Windows Update Agent COM API. No external driver catalog or third-party updater is used.
/// Calls run on a dedicated STA thread because the WUA COM objects are apartment-threaded.
/// </summary>
public static class WindowsUpdateService
{
    private static Task<T> OnSta<T>(Func<T> action)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.TrySetResult(action()); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        }) { IsBackground = true, Name = "GameReady Windows Update" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    private static string Criteria(bool includeDrivers) =>
        includeDrivers ? "IsInstalled=0 and IsHidden=0" : "IsInstalled=0 and IsHidden=0 and Type='Software' and BrowseOnly=0";

    public static Task<IReadOnlyList<WindowsUpdateItem>> ScanAsync(bool includeDrivers) =>
        OnSta(() => Search(Criteria(includeDrivers)));

    public static Task<WindowsUpdateInstallReport> InstallAsync(bool includeDrivers) =>
        OnSta(() => Install(Criteria(includeDrivers)));

    private static IReadOnlyList<WindowsUpdateItem> Search(string criteria)
    {
        object? sessionObject = null, searcherObject = null, resultObject = null, updatesObject = null;
        var found = new List<WindowsUpdateItem>();
        try
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session")
                ?? throw new InvalidOperationException("Windows Update Agent is unavailable on this Windows installation.");
            sessionObject = Activator.CreateInstance(sessionType)
                ?? throw new InvalidOperationException("Could not create a Windows Update session.");
            dynamic session = sessionObject;
            searcherObject = session.CreateUpdateSearcher();
            dynamic searcher = searcherObject;
            resultObject = searcher.Search(criteria);
            dynamic searchResult = resultObject;
            updatesObject = searchResult.Updates;
            dynamic updates = updatesObject;
            int count = (int)updates.Count;
            for (int i = 0; i < count; i++)
            {
                object updateObject = updates.Item(i);
                try
                {
                    dynamic update = updateObject;
                    string title = Convert.ToString(update.Title) ?? "Untitled update";
                    int type = Convert.ToInt32(update.Type);
                    string kind = type == 2 ? "Driver" : "Software";
                    string downloaded = Convert.ToBoolean(update.IsDownloaded) ? "Downloaded" : "Not downloaded";
                    string kb = "";
                    try
                    {
                        dynamic ids = update.KBArticleIDs;
                        var values = new List<string>();
                        for (int k = 0; k < (int)ids.Count; k++) values.Add("KB" + Convert.ToString(ids.Item(k)));
                        if (values.Count > 0) kb = " · " + string.Join(", ", values);
                    }
                    catch { }
                    found.Add(new(title, kind, downloaded + kb, downloaded == "Downloaded"));
                }
                finally { Release(updateObject); }
            }
            AppLog.Info($"Windows Update scan found {found.Count} applicable update(s); drivers included={criteria == "IsInstalled=0 and IsHidden=0"}.");
            return found;
        }
        finally
        {
            Release(updatesObject); Release(resultObject); Release(searcherObject); Release(sessionObject);
        }
    }

    private static WindowsUpdateInstallReport Install(string criteria)
    {
        object? sessionObject = null, searcherObject = null, searchResultObject = null, updatesObject = null;
        object? collectionObject = null, downloaderObject = null, downloadResultObject = null, installerObject = null, installResultObject = null;
        var messages = new List<string>();
        try
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session")
                ?? throw new InvalidOperationException("Windows Update Agent is unavailable.");
            sessionObject = Activator.CreateInstance(sessionType)
                ?? throw new InvalidOperationException("Could not create a Windows Update session.");
            dynamic session = sessionObject;
            searcherObject = session.CreateUpdateSearcher();
            dynamic searcher = searcherObject;
            searchResultObject = searcher.Search(criteria);
            dynamic searchResult = searchResultObject;
            updatesObject = searchResult.Updates;
            dynamic updates = updatesObject;
            int count = (int)updates.Count;
            if (count == 0) return new("Windows reports no applicable updates.", false, messages);

            var collectionType = Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")
                ?? throw new InvalidOperationException("Windows Update collection API is unavailable.");
            collectionObject = Activator.CreateInstance(collectionType)
                ?? throw new InvalidOperationException("Could not create the update collection.");
            dynamic collection = collectionObject;
            var titles = new List<string>();
            for (int i = 0; i < count; i++)
            {
                object updateObject = updates.Item(i);
                dynamic update = updateObject;
                try
                {
                    if (!Convert.ToBoolean(update.EulaAccepted)) update.AcceptEula();
                    collection.Add(updateObject);
                    titles.Add(Convert.ToString(update.Title) ?? "Untitled update");
                }
                finally { Release(updateObject); }
            }
            if (titles.Count == 0) return new("No updates were eligible for installation.", false, messages);

            downloaderObject = session.CreateUpdateDownloader();
            dynamic downloader = downloaderObject;
            downloader.Updates = collectionObject;
            downloadResultObject = downloader.Download();
            dynamic downloadResult = downloadResultObject;
            int downloadCode = Convert.ToInt32(downloadResult.ResultCode);
            if (downloadCode != 2 && downloadCode != 3)
                throw new InvalidOperationException("Windows Update download did not succeed (result code " + downloadCode + ").");

            installerObject = session.CreateUpdateInstaller();
            dynamic installer = installerObject;
            installer.Updates = collectionObject;
            installResultObject = installer.Install();
            dynamic installResult = installResultObject;
            bool reboot = Convert.ToBoolean(installResult.RebootRequired);
            int installCode = Convert.ToInt32(installResult.ResultCode);
            messages.Add("Windows Update Agent installation result code: " + installCode + ".");
            for (int i = 0; i < titles.Count; i++)
            {
                object oneResultObject = installResult.GetUpdateResult(i);
                try
                {
                    dynamic oneResult = oneResultObject;
                    int code = Convert.ToInt32(oneResult.ResultCode);
                    messages.Add(titles[i] + ": result code " + code + ".");
                }
                finally { Release(oneResultObject); }
            }
            AppLog.Info($"Windows Update installation finished. ResultCode={installCode}; reboot required={reboot}; count={titles.Count}.");
            return new(installCode == 2 ? "Installation completed." : "Installation completed with warnings or partial results.", reboot, messages);
        }
        finally
        {
            Release(installResultObject); Release(installerObject); Release(downloadResultObject);
            Release(downloaderObject); Release(collectionObject); Release(updatesObject);
            Release(searchResultObject); Release(searcherObject); Release(sessionObject);
        }
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            try { Marshal.FinalReleaseComObject(value); } catch { }
        }
    }
}
