using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unifetch.Editor
{
    [CustomEditor(typeof(UnifetchConfig))]
    internal sealed class UnifetchConfigEditor : UnityEditor.Editor
    {
        private static Label Heading(string text)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginTop = 8;
            label.style.marginBottom = 3;
            return label;
        }

        private static VisualElement Timing(string title, string path)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            var profile = new Label(title);
            profile.style.width = 98;
            row.Add(profile);
            Cell("Min interval (s)", "_minimumIntervalSeconds", "Minimum time between fetches. Zero disables the interval.");
            Cell("Timeout (s)", "_timeoutSeconds", "Maximum time to wait for a fetch, from 1 to 86400 seconds.");
            return row;

            void Cell(string label, string field, string hint)
            {
                VisualElement cell = path == null
                    ? new Label(label)
                    : new IntegerField { bindingPath = path + "." + field, isDelayed = true };
                cell.tooltip = hint;
                cell.style.flexBasis = 0;
                cell.style.flexGrow = 1;
                cell.style.minWidth = 0;
                row.Add(cell);
            }
        }

        private static string ValidateSettings(SerializedObject source)
        {
            var id = source.FindProperty("_cacheId").stringValue;
            if (string.IsNullOrWhiteSpace(id) || id != id.Trim())
                return "Enter a cache ID without leading or trailing whitespace.";
            foreach (var path in new[] { "_debug", "_release" })
            {
                var timing = source.FindProperty(path);
                var timeout = timing.FindPropertyRelative("_timeoutSeconds").intValue;
                if (timeout < 1 || timeout > 86400 || timing.FindPropertyRelative("_minimumIntervalSeconds").intValue < 0)
                    return "Use a non-negative interval and a timeout of 1 to 86400 seconds.";
            }
            return null;
        }

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            root.Add(Heading("Remote fetch"));
            root.Add(new PropertyField(serializedObject.FindProperty("_fetchEnabled"), "Fetch enabled"));
            var local = new HelpBox("Local only. Fetches are disabled and cached remote values are ignored.", HelpBoxMessageType.Info);
            root.Add(local);
            root.Add(new PropertyField(serializedObject.FindProperty("_cacheId"), "Cache ID"));
            root.Add(Timing("Profile", null));
            root.Add(Timing("Editor / Debug", "_debug"));
            root.Add(Timing("Release", "_release"));
            var error = new HelpBox("", HelpBoxMessageType.Error);
            root.Add(error);
            root.Add(Heading("Local defaults"));
            root.Add(new EntryList(serializedObject));
            Refresh(serializedObject);
            root.TrackSerializedObjectValue(serializedObject, Refresh);
            return root;

            void Refresh(SerializedObject source)
            {
                local.style.display = source.FindProperty("_fetchEnabled").boolValue ? DisplayStyle.None : DisplayStyle.Flex;
                var issue = ValidateSettings(source);
                error.text = issue ?? "";
                error.style.display = issue == null ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }
    }

    internal sealed class EntryList : VisualElement
    {
        private sealed class RowData
        {
            public int index;
            public string key;
            public ConfigType type;
            public string value;
            public string error;
        }

        private readonly SerializedObject _source;
        private readonly List<RowData> _rows = new();
        private readonly List<RowData> _visible = new();
        private readonly ToolbarSearchField _search = new() { placeholderText = "Find key, type or value" };
        private readonly Toggle _errors = new() { text = "Errors" };
        private readonly Label _count = new();
        private readonly ListView _list = new();
        private readonly VisualElement _details = new();
        private readonly TextField _key = new("Key");
        private readonly EnumField _type = new("Type", ConfigType.String);
        private readonly TextField _value = new("Value") { multiline = true, verticalScrollerVisibility = ScrollerVisibility.Auto };
        private readonly HelpBox _error = new("", HelpBoxMessageType.Error);
        private int _selected = -1;

        private SerializedProperty Entries => _source.FindProperty("_entries");

        internal EntryList(SerializedObject source)
        {
            _source = source;
            _search.style.width = StyleKeyword.Auto;
            _search.style.minWidth = 0;
            _search.style.alignSelf = Align.Stretch;
            _search.RegisterValueChangedCallback(_ => Filter(false));
            Add(_search);
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            _count.style.flexGrow = 1;
            _count.style.minWidth = 0;
            _count.style.whiteSpace = WhiteSpace.Normal;
            _errors.RegisterValueChangedCallback(_ => Filter(false));
            bar.Add(_count);
            bar.Add(_errors);
            bar.Add(new Button(AddEntry) { text = "Add" });
            Add(bar);
            _list.showBorder = true;
            _list.fixedItemHeight = 24;
            _list.selectionType = SelectionType.Single;
            _list.showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly;
            _list.makeItem = MakeRow;
            _list.bindItem = BindRow;
            _list.itemsSource = _visible;
            _list.selectionChanged += _ =>
            {
                if (_list.selectedItem is RowData row)
                    Select(row);
            };
            Add(_list);
            _details.style.marginTop = 6;
            _value.style.minHeight = 42;
            _value.style.maxHeight = 160;
            _value.style.whiteSpace = WhiteSpace.Normal;
            _details.Add(_key);
            _details.Add(_type);
            _details.Add(_value);
            _details.Add(_error);
            var remove = new Button(RemoveEntry) { text = "Remove selected" };
            remove.style.alignSelf = Align.FlexEnd;
            _details.Add(remove);
            Add(_details);
            _key.RegisterValueChangedCallback(e => Edit(entry => entry.FindPropertyRelative("_key").stringValue = e.newValue));
            _type.RegisterValueChangedCallback(e =>
                Edit(entry => entry.FindPropertyRelative("_type").intValue = (int)(ConfigType)e.newValue));
            _value.RegisterValueChangedCallback(e => Edit(entry => entry.FindPropertyRelative("_value").stringValue = e.newValue));
            Refresh();
            this.TrackSerializedObjectValue(_source, _ => Refresh());
        }

        private static VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            for (int i = 0; i < 3; i++)
            {
                var cell = new Label { enableRichText = false };
                cell.style.flexBasis = i == 1 ? 64 : 0;
                cell.style.flexGrow = i == 1 ? 0 : 1;
                cell.style.minWidth = 0;
                cell.style.overflow = Overflow.Hidden;
                cell.style.textOverflow = TextOverflow.Ellipsis;
                row.Add(cell);
            }
            return row;
        }

        private static string Validate(RowData row, HashSet<string> duplicates)
        {
            if (string.IsNullOrWhiteSpace(row.key) || row.key != row.key.Trim())
                return "Enter a key without leading or trailing whitespace.";
            if (duplicates.Contains(row.key))
                return "This key is already in use. Keys are case-sensitive.";
            if (ConfigValue.TryParse(row.type, row.value, out _))
                return null;
            return row.type switch
            {
                ConfigType.Boolean => "Use true, false, 1 or 0.",
                ConfigType.Integer => "Enter a signed 64-bit integer.",
                ConfigType.Number => "Enter a finite number. Use a dot as the decimal separator.",
                ConfigType.Json => "Enter valid JSON.",
                ConfigType.Bytes => "Enter Base64-encoded bytes.",
                _ => "Invalid value."
            };
        }

        private void BindRow(VisualElement item, int index)
        {
            var row = _visible[index];
            var key = string.IsNullOrEmpty(row.key) ? "(no key)" : row.key;
            ((Label)item[0]).text = row.error == null ? key : "!  " + key;
            ((Label)item[1]).text = row.type.ToString();
            ((Label)item[2]).text = row.value.Substring(0, Math.Min(row.value.Length, 100)).Replace('\n', ' ');
            item.tooltip = row.error ?? key;
        }

        private void Refresh()
        {
            var entries = Entries;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var duplicates = new HashSet<string>(StringComparer.Ordinal);
            _rows.Clear();
            for (int i = 0, count = entries.arraySize; i < count; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                var key = entry.FindPropertyRelative("_key").stringValue;
                if (!seen.Add(key))
                    duplicates.Add(key);
                _rows.Add(new RowData
                {
                    index = i, key = key, type = (ConfigType)entry.FindPropertyRelative("_type").intValue,
                    value = entry.FindPropertyRelative("_value").stringValue
                });
            }
            int errors = 0;
            foreach (var row in _rows)
            {
                row.error = Validate(row, duplicates);
                if (row.error != null)
                    errors++;
            }
            _errors.text = $"Errors ({errors})";
            Filter(true);
        }

        private void Filter(bool editing)
        {
            var query = _search.value?.Trim() ?? "";
            bool Match(string text) => text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            _visible.Clear();
            foreach (var row in _rows)
            {
                // При исправлении ошибки или переименовании ключа не убираем строку из-под курсора.
                bool selected = editing && row.index == _selected;
                bool matches = (!_errors.value || row.error != null) &&
                    (Match(row.key) || Match(row.value) || Match(row.type.ToString()));
                if (selected || matches)
                    _visible.Add(row);
            }
            _count.text = _rows.Count == 0 ? "Add a local default to get started." :
                _visible.Count == 0 ? "No matching entries." : $"{_visible.Count} of {_rows.Count} entries";
            _list.style.display = _visible.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _list.style.height = 24 * Math.Min(8, _visible.Count) + 2;
            _list.RefreshItems();
            int index = _visible.FindIndex(row => row.index == _selected);
            if (index < 0 && _visible.Count > 0)
                index = 0;
            _list.SetSelectionWithoutNotify(index < 0 ? Array.Empty<int>() : new[] { index });
            Select(index < 0 ? null : _visible[index]);
            if (!editing && index >= 0)
                _list.ScrollToItem(index);
        }

        private void Select(RowData row)
        {
            _selected = row?.index ?? -1;
            _details.style.display = row == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (row == null)
                return;
            if (_key.value != row.key)
                _key.SetValueWithoutNotify(row.key);
            if (!Equals(_type.value, row.type))
                _type.SetValueWithoutNotify(row.type);
            if (_value.value != row.value)
                _value.SetValueWithoutNotify(row.value);
            _error.text = row.error ?? "";
            _error.style.display = row.error == null ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void Edit(Action<SerializedProperty> change)
        {
            var entries = Entries;
            if (_selected < 0 || _selected >= entries.arraySize)
                return;
            change(entries.GetArrayElementAtIndex(_selected));
            _source.ApplyModifiedProperties();
        }

        private void AddEntry()
        {
            _search.SetValueWithoutNotify("");
            _errors.SetValueWithoutNotify(false);
            var entries = Entries;
            _selected = entries.arraySize;
            entries.arraySize++;
            Edit(entry =>
            {
                entry.FindPropertyRelative("_key").stringValue = "";
                entry.FindPropertyRelative("_type").intValue = (int)ConfigType.String;
                entry.FindPropertyRelative("_value").stringValue = "";
            });
            Refresh();
            schedule.Execute(() =>
            {
                if (_selected < 0)
                    return;
                _list.ScrollToItem(_list.selectedIndex);
                _key.Focus();
            });
        }

        private void RemoveEntry()
        {
            var entries = Entries;
            if (_selected < 0 || _selected >= entries.arraySize)
                return;
            entries.DeleteArrayElementAtIndex(_selected);
            _selected = -1;
            _source.ApplyModifiedProperties();
            Refresh();
        }
    }
}
