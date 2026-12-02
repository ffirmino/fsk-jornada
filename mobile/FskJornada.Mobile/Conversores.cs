using System.Globalization;

namespace FskJornada.Mobile;

// Conversores transformam o valor do ViewModel no que a tela precisa (ex.: texto → visível ou não).
// Ficam registrados em App.xaml e são usados com Converter={StaticResource TemTexto}.

/// <summary>Texto preenchido → true.</summary>
public sealed class TemTexto : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => !string.IsNullOrWhiteSpace(value as string);
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Número maior que zero → true.</summary>
public sealed class MaiorQueZero : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int n && n > 0;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Zero → true (para mostrar "lista vazia").</summary>
public sealed class Zero : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int n && n == 0;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
