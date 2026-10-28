using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// The name you go by online: typed on the start board, saved on this computer, used for your Epic display name
    /// and your lobby's name ("Aaron's lobby").
    /// </summary>
    public static class PlayerName
    {
        private const string Key = "DonkaPhiPisa.PlayerName";
        public const int MaxLength = 16;

        public static string Value
        {
            get
            {
                string name = PlayerPrefs.GetString(Key, "");
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = "Pledge" + Random.Range(100, 1000); // something until they pick one
                    Value = name;
                }
                return name;
            }
            set
            {
                string name = Clean(value);
                if (name.Length == 0) return;
                PlayerPrefs.SetString(Key, name);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Trims it and cuts it to MaxLength; letters, numbers, spaces and _ - . only.</summary>
        public static string Clean(string name)
        {
            if (name == null) return "";
            var sb = new System.Text.StringBuilder();
            foreach (char c in name.Trim())
                if (sb.Length < MaxLength && (char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-' || c == '.'))
                    sb.Append(c);
            return sb.ToString().Trim();
        }
    }
}
