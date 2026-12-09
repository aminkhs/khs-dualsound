using KhsDualSound.App.Models;

namespace KhsDualSound.App.Audio;

public sealed record ValidationResult(bool IsValid, string? ErrorMessage);

public static class RoutingValidator
{
    public static ValidationResult Validate(
        RoutingMode mode,
        string? outputAId,
        string? outputBId,
        string? activeVirtualDeviceId,
        IReadOnlyCollection<AudioDeviceInfo> availableDevices)
    {
        if (string.IsNullOrWhiteSpace(outputAId) || string.IsNullOrWhiteSpace(outputBId))
        {
            return new ValidationResult(false, "لطفاً هر دو دستگاه خروجی اول و دوم را انتخاب کنید.");
        }

        if (string.Equals(outputAId, outputBId, StringComparison.OrdinalIgnoreCase))
        {
            return new ValidationResult(false, "خروجی اول و دوم نمی‌توانند یک دستگاه یکسان باشند.");
        }

        if (mode == RoutingMode.VirtualHub)
        {
            if (string.IsNullOrWhiteSpace(activeVirtualDeviceId))
            {
                return new ValidationResult(false, "هیچ درایور صوتی مجازی فعالی برای حالت هاب مجازی یافت نشد.");
            }

            if (string.Equals(outputAId, activeVirtualDeviceId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(outputBId, activeVirtualDeviceId, StringComparison.OrdinalIgnoreCase))
            {
                return new ValidationResult(false, "دستگاه ورودی مجازی را نمی‌توان به عنوان خروجی صدا انتخاب کرد (جلوگیری از حلقه بازخورد).");
            }
        }

        bool hasA = availableDevices.Any(d => string.Equals(d.Id, outputAId, StringComparison.OrdinalIgnoreCase));
        bool hasB = availableDevices.Any(d => string.Equals(d.Id, outputBId, StringComparison.OrdinalIgnoreCase));

        if (!hasA)
            return new ValidationResult(false, "دستگاه خروجی اول در دسترس نیست.");

        if (!hasB)
            return new ValidationResult(false, "دستگاه خروجی دوم در دسترس نیست.");

        return new ValidationResult(true, null);
    }
}
