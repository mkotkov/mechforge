using Microsoft.Win32;
using MechForge.Core.Contracts;

namespace MechForge.Wpf.Services;

public sealed class WpfFileDialogService : IFileDialogService
{
    public string? PickSaveFile(string filter, string defaultFileName)
    {
        var dlg = new SaveFileDialog
        {
            Filter = filter,
            FileName = defaultFileName
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? PickOpenFile(string filter)
    {
        var dlg = new OpenFileDialog
        {
            Filter = filter
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }
}
