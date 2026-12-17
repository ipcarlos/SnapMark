using System.Windows;
using System.Windows.Controls;

namespace SnapMark.UI;

public partial class LanguagePicker : UserControl
{
    public LanguagePicker() => InitializeComponent();

    private void Choose(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && sender is RadioButton { Tag: string language }) Languages.Select(language);
    }
}
