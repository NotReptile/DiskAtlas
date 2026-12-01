using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
namespace DiskAtlas;
public sealed class NodeIconConverter : MarkupExtension, IValueConverter
{
    public override object ProvideValue(IServiceProvider serviceProvider) => this;
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? "▸" : "·";
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
