#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using RD.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace PlanetIO.Bootstrap
{
	internal sealed class WebEnglishLocalizationProvider : ILocalizationProvider
	{
		private const string English = "en";
		private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo(English);
		private readonly StringTable _table;

		public WebEnglishLocalizationProvider()
		{
			_table = Resources.Load<StringTable>("PlanetIOWebStrings");
			if (_table == null)
			{
				throw new InvalidOperationException("The WebGL English string table is missing.");
			}
		}

		public string CurrentLocale => English;

		public IReadOnlyCollection<string> AvailableLocales { get; } = Array.AsReadOnly(new[] { English });

		public event Action<LocaleChanged> LocaleChanged
		{
			add { }
			remove { }
		}

		public bool TryGet(string key, object[] arguments, out string text)
		{
			StringTableEntry entry = _table.GetEntry(key);
			text = entry?.GetLocalizedString(EnglishCulture, arguments, null);

			return !string.IsNullOrEmpty(text);
		}

		public async Awaitable SetLocaleAsync(string locale, CancellationToken cancellationToken = default)
		{
			await Awaitable.MainThreadAsync();
			cancellationToken.ThrowIfCancellationRequested();
			if (!string.Equals(locale, English, StringComparison.OrdinalIgnoreCase))
			{
				throw new LocaleNotAvailableException(locale, AvailableLocales);
			}
		}
	}
}
#endif
