using Avalonia.Controls;
using Avalonia.Input;

namespace colats.Views;

public partial class ServicesView : UserControl
{
    public ServicesView()
    {
        InitializeComponent();

        // Wire Enter key on the console input box to the SendConsoleInput command.
        ConsoleInputBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && DataContext is ViewModels.ServicesViewModel vm)
            {
                vm.SendConsoleInputCommand.Execute(null);
                e.Handled = true;
            }
        };
    }
}
