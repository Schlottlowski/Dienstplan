using System.Runtime.InteropServices;
using Dienstplan.Core;

namespace Dienstplan.App;

public static class OutlookDraftService
{
    // Late binding, damit kein Office-Interop-Paket nötig ist. Der Entwurf wird nur angezeigt, nie gesendet.
    public static void CreateDraft(OutlookDraft draft, string attachmentPath)
    {
        var type = Type.GetTypeFromProgID("Outlook.Application")
            ?? throw new InvalidOperationException(
                "Outlook wurde nicht gefunden. Der Entwurf kann nur mit installiertem klassischem Outlook erstellt werden.");

        object? application = null;
        object? mail = null;
        try
        {
            application = Activator.CreateInstance(type)
                ?? throw new InvalidOperationException("Outlook konnte nicht gestartet werden.");
            dynamic outlook = application;
            mail = outlook.CreateItem(0);
            dynamic item = mail;
            item.To = string.Join("; ", draft.To);
            item.CC = string.Join("; ", draft.Cc);
            item.Subject = draft.Subject;
            item.Body = draft.Body;
            item.Attachments.Add(attachmentPath);
            item.Display();
        }
        catch (COMException ex)
        {
            throw new InvalidOperationException($"Outlook-Entwurf konnte nicht erstellt werden: {ex.Message}", ex);
        }
        finally
        {
            if (mail is not null)
                Marshal.ReleaseComObject(mail);
            if (application is not null)
                Marshal.ReleaseComObject(application);
        }
    }
}
