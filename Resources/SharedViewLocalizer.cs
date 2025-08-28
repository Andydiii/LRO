using Microsoft.Extensions.Localization;

namespace LRSFormApp.Resources;

public class SharedViewLocalizer
{
    private readonly IStringLocalizer _localizer;

    public SharedViewLocalizer(IStringLocalizerFactory factory)
    {
        _localizer = factory.Create("SharedResource", typeof(SharedResource).Assembly.FullName);
    }

    public LocalizedString this[string key] => _localizer[key];

    public LocalizedString GetLocalizedString(string key)
    {
        return _localizer[key];
    }
}
