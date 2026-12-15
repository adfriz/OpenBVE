
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
#if NETFRAMEWORK || WINDOWS
using System.Windows.Forms;
#endif

namespace OpenBveApi.Interface {
	public static partial class Translations {

		/// <summary>Reports a language loading error (dialog on Windows, console elsewhere).</summary>
		private static void ShowLanguageError(string message)
		{
#if NETFRAMEWORK || WINDOWS
			MessageBox.Show(message, "", MessageBoxButtons.OK, MessageBoxIcon.Warning);
#else
			Console.Error.WriteLine(message);
#endif
		}


		/// <summary>Loads all available language files from the specified folder</summary>
        public static void LoadLanguageFiles(string languageFolder)
        {
            LoadLanguageFiles(languageFolder, null);
        }

        /// <summary>Loads all available language files, fully loading the fallback and selected language.</summary>
        public static void LoadLanguageFiles(string languageFolder, string selectedLanguageCode) {
			if (AvailableNewLanguages.Count > 2)
			{
				// Don't re-load languages if already present, e.g. restart
				return;
			}
			if (!Directory.Exists(languageFolder))
			{
				ShowLanguageError(@"The default language files have been moved or deleted.");
				LoadEmbeddedLanguage();
				return;
			}
            try {
				string[] languageFiles = Directory.GetFiles(languageFolder, "*.xlf");
	            if (languageFiles.Length == 0)
	            {
		            ShowLanguageError(@"No valid language files were found.");
					LoadEmbeddedLanguage();
		            return;
	            }
                foreach (string language in languageFiles) {
	                try
	                {
		                using (FileStream stream = new FileStream(language, FileMode.Open, FileAccess.Read))
		                {
			                string code = System.IO.Path.GetFileNameWithoutExtension(language);
			                AvailableNewLanguages.Add(code, new NewLanguage(stream, language, true));
		                }
	                }
	                catch
	                {
						//Corrupt language file? Just ignore
	                }
                }
	            // Priority order for the expensive full parse: en-US is always the fallback,
	            // then the player's selected language. Everything else loads on first use.
                NewLanguage fallbackLanguage;
                if (AvailableNewLanguages.TryGetValue("en-US", out fallbackLanguage))
                {
	                fallbackLanguage.EnsureFullyLoaded();
                }
                NewLanguage selectedLanguage;
                if (!string.IsNullOrEmpty(selectedLanguageCode) &&
                    AvailableNewLanguages.TryGetValue(selectedLanguageCode, out selectedLanguage))
                {
	                selectedLanguage.EnsureFullyLoaded();
                }
            } catch {
                ShowLanguageError(@"An error occured whilst attempting to load the default language files.");
	            LoadEmbeddedLanguage();
            }
        }

		/// <summary>Loads the embedded default language</summary>
		private static void LoadEmbeddedLanguage()
		{
			NewLanguage l = new NewLanguage(Resource.en_US);
			AvailableNewLanguages.Add("en-US", l);
			CurrentLanguageCode = "en-US";
		}

#if NETFRAMEWORK || WINDOWS
		/// <summary>Populates a list of languages in a combobox</summary>
		/// <param name="comboboxLanguages">The combobox to populate</param>
        public static void ListLanguages(ComboBox comboboxLanguages)
		{
			blockComboBox = true;
			comboboxLanguages.DataSource = null;
            comboboxLanguages.Items.Clear();

            // Add the display names directly: binding the dictionary with
            // DisplayMember = "Value" shows the language codes instead.
            // The selected language is resolved by index in SelectedLanguage.
            int idx = -1;
			int i = 0;
			foreach (KeyValuePair<string, NewLanguage> kvp in AvailableNewLanguages)
			{
				comboboxLanguages.Items.Add(string.IsNullOrEmpty(kvp.Value.Name) ? kvp.Key : kvp.Value.Name);
				if (kvp.Key == CurrentLanguageCode)
				{
					idx = i;
				}
				i++;
			}

			if (idx != -1)
			{
				comboboxLanguages.SelectedIndex = idx;
			}

			blockComboBox = false;
		}

		private static bool GetSelectedLanguage(ComboBox comboboxLanguages, out KeyValuePair<string, NewLanguage> kvp)
		{
			kvp = default(KeyValuePair<string, NewLanguage>);
			if (comboboxLanguages.SelectedIndex < 0 || comboboxLanguages.SelectedIndex >= AvailableNewLanguages.Count)
			{
				return false;
			}
			kvp = AvailableNewLanguages.ElementAt(comboboxLanguages.SelectedIndex);
			return true;
		}

		private static bool blockComboBox = false;

		/// <summary>Attempts to set the flag image for the selected language code</summary>
		/// <param name="flagFolder">The folder containing flag images</param>
		/// <param name="currentLanguageCodeArgument">The language code we wish to get the flag for</param>
		/// <param name="comboboxLanguages">A reference to the combobox used to select the UI language</param>
		/// <param name="languageImage">The path to the returned language image</param>
		/// <returns>True if we have found and successfully loaded the flag image</returns>
		public static bool SelectedLanguage(string flagFolder, ref string currentLanguageCodeArgument, ComboBox comboboxLanguages, out string languageImage)
		{
			languageImage = Path.CombineFile(flagFolder, "unknown.png");
			if (!GetSelectedLanguage(comboboxLanguages, out KeyValuePair<string, NewLanguage> kvp))
			{
				return false;
			}
			if (!blockComboBox)
			{
				CurrentLanguageCode = kvp.Value.Code;
				currentLanguageCodeArgument = kvp.Value.Code;
			}
			
			if (!string.IsNullOrEmpty(kvp.Value.Flag))
			{
				languageImage = Path.CombineFile(flagFolder, kvp.Value.Flag);
			}
			if (!File.Exists(languageImage)) 
			{
				languageImage = Path.CombineFile(flagFolder, "unknown.png");
			}
			return true;
        }

		/// <summary>Selects a language</summary>
		/// <param name="currentLanguageCodeArgument">The language code to select</param>
		/// <param name="comboboxLanguages">A reference to the combobox used to select the UI language</param>
		/// <returns>True if the language was found and selected successfully</returns>
        public static bool SelectedLanguage(ref string currentLanguageCodeArgument, ComboBox comboboxLanguages) {
			if (!GetSelectedLanguage(comboboxLanguages, out KeyValuePair<string, NewLanguage> kvp))
			{
				return false;
			}
			if (!blockComboBox)
			{
				CurrentLanguageCode = kvp.Value.Code;
				currentLanguageCodeArgument = kvp.Value.Code;
			}
			
			return true;
		}
#endif

		internal static readonly Dictionary<string, NewLanguage> AvailableNewLanguages = new Dictionary<string, NewLanguage>();

		/// <summary>Number of loaded languages (for GLUI hosts, which cannot access the internal table).</summary>
		public static int LanguageCount => AvailableNewLanguages.Count;

		/// <summary>Display name (or code) of the language at an index, mirroring ListLanguages order.</summary>
		public static string GetLanguageDisplayName(int index)
		{
			KeyValuePair<string, NewLanguage> kvp = AvailableNewLanguages.ElementAt(index);
			return string.IsNullOrEmpty(kvp.Value.Name) ? kvp.Key : kvp.Value.Name;
		}

		/// <summary>Index of a language code, or -1 (mirrors ListLanguages selection).</summary>
		public static int GetLanguageIndex(string code)
		{
			int i = 0;
			foreach (KeyValuePair<string, NewLanguage> kvp in AvailableNewLanguages)
			{
				if (kvp.Key == code) return i;
				i++;
			}
			return -1;
		}

		/// <summary>Language code at an index (mirrors SelectedLanguage resolution).</summary>
		public static string GetLanguageCodeAt(int index)
		{
			return AvailableNewLanguages.ElementAt(index).Value.Code;
		}

		/// <summary>Flag image path for a language code, falling back to unknown.png.</summary>
		public static string GetLanguageFlagPath(string flagFolder, string code)
		{
			string languageImage = Path.CombineFile(flagFolder, "unknown.png");
			if (AvailableNewLanguages.TryGetValue(code, out NewLanguage language) && !string.IsNullOrEmpty(language.Flag))
			{
				languageImage = Path.CombineFile(flagFolder, language.Flag);
			}
			if (!File.Exists(languageImage))
			{
				languageImage = Path.CombineFile(flagFolder, "unknown.png");
			}
			return languageImage;
		}


	}
}
