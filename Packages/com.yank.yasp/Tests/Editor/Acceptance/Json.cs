using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Unity.Mathematics;

namespace YanK.Yasp.Editor.Tests.Acceptance
{
    // A file of the data set, or one of our own JSON files, that can't be used as it is.
    internal sealed class DataSetException : Exception
    {
        public DataSetException(string message) : base(message) { }
    }

    // One JSON value. Errors name the file, line and field but never the value, because validate cases are read here too.
    internal sealed class Json
    {
        private readonly string _file;
        private readonly string _path;
        private readonly int _line;
        private readonly object _value;
        private readonly HashSet<string> _read = new HashSet<string>();

        private Json(string file, string path, int line, object value)
        {
            _file = file;
            _path = path;
            _line = line;
            _value = value;
        }

        public static Json Parse(string text, string file) => new Parser(text, file).ReadFile();

        // A field that has to be there.
        public Json this[string name] => Optional(name) ?? throw Error($"field '{name}' is missing");

        // Null when the field isn't there.
        public Json Optional(string name)
        {
            _read.Add(name);
            return Fields.TryGetValue(name, out Json field) ? field : null;
        }

        public bool IsObject => _value is Dictionary<string, Json>;

        public IEnumerable<string> Names => Fields.Keys;

        // Looking at these doesn't count as reading them, so RejectOthers still finds what nobody uses.
        public IEnumerable<KeyValuePair<string, Json>> All => Fields;

        public List<Json> Items => As<List<Json>>("a list");

        public string Text => As<string>("text");

        public bool Bool => As<bool>("true or false");

        public double Number => As<double>("a number");

        public int Int
        {
            get
            {
                double number = Number;
                if (number != Math.Floor(number) || Math.Abs(number) > int.MaxValue) throw Error("expected a whole number");
                return (int)number;
            }
        }

        // The place of something in a list with this many items.
        public int Index(int count, string list) => Int >= 0 && Int < count ? Int : throw Error("isn't one of the " + list);

        // Text that names an enum value in camelCase.
        public T OneOf<T>() where T : struct
        {
            string text = Text;
            foreach (T value in Enum.GetValues(typeof(T)))
                if (CamelCase(value.ToString()) == text) return value;
            throw Error("expected one of " + string.Join(", ", Enum.GetNames(typeof(T)).Select(CamelCase)));
        }

        public static string CamelCase(string name) => char.ToLowerInvariant(name[0]) + name.Substring(1);

        public float3 Float3
        {
            get
            {
                float[] v = Floats(3);
                return new float3(v[0], v[1], v[2]);
            }
        }

        public quaternion Rotation
        {
            get
            {
                float[] v = Floats(4);
                var rotation = new quaternion(v[0], v[1], v[2], v[3]);
                if (!IsRotation(rotation)) throw Error("expected a rotation with length 1");
                return math.normalize(rotation);
            }
        }

        // Call after reading all known fields, so that a field we don't know isn't silently ignored.
        public void RejectOthers()
        {
            var others = Fields.Keys.Where(name => !_read.Contains(name)).ToList();
            if (others.Count > 0) throw Error("unknown field " + string.Join(", ", others.Select(name => $"'{name}'")));
        }

        public DataSetException Error(string problem) => Error(_file, _line, (_path == "" ? "" : _path + ": ") + problem);

        public static string Quote(string text)
        {
            var quoted = new StringBuilder("\"");
            foreach (char c in text)
            {
                if (c == '"' || c == '\\') quoted.Append('\\').Append(c);
                else if (c < ' ') quoted.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else quoted.Append(c);
            }
            return quoted.Append('"').ToString();
        }

        public static bool IsRotation(quaternion rotation) => math.abs(math.length(rotation.value) - 1) < 0.001f;

        private static DataSetException Error(string file, int line, string problem) => new DataSetException($"{file} line {line}: {problem}");

        private Dictionary<string, Json> Fields => As<Dictionary<string, Json>>("an object");

        private T As<T>(string expected) => _value is T value ? value : throw Error("expected " + expected);

        private float[] Floats(int count)
        {
            List<Json> items = Items;
            if (items.Count != count) throw Error($"expected {count} numbers");
            return items.Select(item => (float)item.Number).ToArray();
        }

        private sealed class Parser
        {
            private readonly string _text;
            private readonly string _file;
            private int _at;
            private int _line = 1;

            public Parser(string text, string file)
            {
                _text = text;
                _file = file;
            }

            public Json ReadFile()
            {
                Json value = ReadValue("");
                if (Peek() != '\0') throw Error("expected the end of the file");
                return value;
            }

            private Json ReadValue(string path)
            {
                char next = Peek();
                int line = _line;
                object value;
                if (next == '{') value = ReadObject(path);
                else if (next == '[') value = ReadList(path);
                else if (next == '"') value = ReadText();
                else if (next == '-' || char.IsDigit(next)) value = ReadNumber();
                else if (TakeWord("true")) value = true;
                else if (TakeWord("false")) value = false;
                else if (TakeWord("null")) value = null;
                else throw Error("expected a value");
                return new Json(_file, path, line, value);
            }

            private Dictionary<string, Json> ReadObject(string path)
            {
                var fields = new Dictionary<string, Json>();
                Take('{');
                if (TryTake('}')) return fields;
                do
                {
                    if (Peek() != '"') throw Error("expected a field name");
                    string name = ReadText();
                    if (fields.ContainsKey(name)) throw Error($"field '{name}' is there twice");
                    Take(':');
                    fields.Add(name, ReadValue(path == "" ? name : path + "." + name));
                } while (TryTake(','));
                Take('}');
                return fields;
            }

            private List<Json> ReadList(string path)
            {
                var items = new List<Json>();
                Take('[');
                if (TryTake(']')) return items;
                do items.Add(ReadValue($"{path}[{items.Count}]"));
                while (TryTake(','));
                Take(']');
                return items;
            }

            private string ReadText()
            {
                var text = new StringBuilder();
                _at++;
                while (true)
                {
                    char c = Next();
                    if (c == '"') return text.ToString();
                    if (c < ' ') throw Error("text isn't closed");
                    text.Append(c == '\\' ? ReadEscape() : c);
                }
            }

            private char ReadEscape()
            {
                char c = Next();
                switch (c)
                {
                    case '"': case '\\': case '/': return c;
                    case 'b': return '\b';
                    case 'f': return '\f';
                    case 'n': return '\n';
                    case 'r': return '\r';
                    case 't': return '\t';
                    case 'u':
                        if (_at + 4 <= _text.Length && ushort.TryParse(_text.Substring(_at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code))
                        {
                            _at += 4;
                            return (char)code;
                        }
                        break;
                }
                throw Error("unknown escape in text");
            }

            private object ReadNumber()
            {
                int start = _at;
                while (_at < _text.Length && (char.IsDigit(_text[_at]) || "+-.eE".IndexOf(_text[_at]) >= 0)) _at++;
                // Too large is infinity in some runtimes and not a number in others.
                if (!double.TryParse(_text.Substring(start, _at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || double.IsInfinity(number))
                    throw Error("expected a number");
                return number;
            }

            // The next character that isn't white space, or '\0' at the end.
            private char Peek()
            {
                while (_at < _text.Length && " \t\r\n".IndexOf(_text[_at]) >= 0)
                    if (_text[_at++] == '\n') _line++;
                return _at < _text.Length ? _text[_at] : '\0';
            }

            private char Next() => _at < _text.Length ? _text[_at++] : '\0';

            private void Take(char c)
            {
                if (!TryTake(c)) throw Error($"expected '{c}'");
            }

            private bool TryTake(char c)
            {
                if (Peek() != c) return false;
                _at++;
                return true;
            }

            private bool TakeWord(string word)
            {
                if (string.CompareOrdinal(_text, _at, word, 0, word.Length) != 0) return false;
                _at += word.Length;
                return true;
            }

            private DataSetException Error(string problem) => Json.Error(_file, _line, problem);
        }
    }
}
