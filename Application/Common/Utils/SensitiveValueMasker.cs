namespace MicroERP.Application.Common.Utils;

public static class SensitiveValueMasker
{
    public static string? Mask(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return null;

        if (value.Length <= 4)
            return new string('*', value.Length);

        return string.Concat(
            new string('*', value.Length - 4),
            value.Substring(value.Length - 4));
    }
}
