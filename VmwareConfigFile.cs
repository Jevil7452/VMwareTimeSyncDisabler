using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace VMwareTimeSyncDisabler
{
    /// <summary>
    /// A file in VMware's <c>key = "value"</c> format (.vmx, .vmls).
    /// </summary>
    internal class VmwareConfigFile
    {
        // The files can be in any code page (see the .encoding key). Latin-1 maps every byte to
        // one character and back, so lines we don't touch are always saved exactly as they were.
        private static readonly Encoding RawEncoding = Encoding.GetEncoding(28591);

        private static readonly Regex LineRegex = new Regex("^\\s*([^\\s=#]+)\\s*=\\s*(?:\"(.*)\"|(.*?))\\s*$");

        private readonly string path;
        private readonly string newLine;
        private readonly List<string> lines;
        private readonly Encoding valueEncoding;

        public VmwareConfigFile(string path)
        {
            this.path = path;

            string text = RawEncoding.GetString(File.ReadAllBytes(path));
            newLine = text.Contains("\r\n") || !text.Contains("\n") ? "\r\n" : "\n";
            lines = Regex.Split(text, "\r?\n").ToList();
            if (lines[lines.Count - 1].Length == 0)
            {
                lines.RemoveAt(lines.Count - 1);
            }

            valueEncoding = FindEncoding(GetRawValues(".encoding").LastOrDefault());
        }

        /// <summary>All keys and their values, in file order.</summary>
        public IEnumerable<KeyValuePair<string, string>> Entries
        {
            get
            {
                return lines.Select(line => LineRegex.Match(line))
                    .Where(match => match.Success)
                    .Select(match => new KeyValuePair<string, string>(match.Groups[1].Value, Decode(RawValue(match))));
            }
        }

        /// <summary>Returns the value of a key, or null if the file doesn't have it.</summary>
        public string GetValue(string key)
        {
            string raw = GetRawValues(key).LastOrDefault();
            return raw == null ? null : Decode(raw);
        }

        /// <summary>Sets a key in place, or adds it at the end. Duplicates of the key are removed.</summary>
        public void SetValue(string key, string asciiValue)
        {
            string newLineText = key + " = \"" + asciiValue + "\"";
            int first = lines.FindIndex(line => IsKey(line, key));
            if (first < 0)
            {
                lines.Add(newLineText);
                return;
            }

            lines[first] = newLineText;
            for (int i = lines.Count - 1; i > first; i--)
            {
                if (IsKey(lines[i], key))
                {
                    lines.RemoveAt(i);
                }
            }
        }

        public void Save()
        {
            File.WriteAllBytes(path, RawEncoding.GetBytes(string.Join(newLine, lines) + newLine));
        }

        private IEnumerable<string> GetRawValues(string key)
        {
            return lines.Where(line => IsKey(line, key)).Select(line => RawValue(LineRegex.Match(line)));
        }

        private static bool IsKey(string line, string key)
        {
            Match match = LineRegex.Match(line);
            return match.Success && match.Groups[1].Value.Equals(key, StringComparison.OrdinalIgnoreCase);
        }

        private static string RawValue(Match match)
        {
            return match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
        }

        private string Decode(string raw)
        {
            // VMware escapes special characters as |XX, for example |22 for a quote
            string unescaped = Regex.Replace(raw, "\\|([0-9A-Fa-f]{2})",
                match => ((char)Convert.ToByte(match.Groups[1].Value, 16)).ToString());
            return valueEncoding.GetString(RawEncoding.GetBytes(unescaped));
        }

        private static Encoding FindEncoding(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return Encoding.Default;
            }

            try
            {
                return Encoding.GetEncoding(name);
            }
            catch (ArgumentException)
            {
                return Encoding.Default;
            }
        }
    }
}
