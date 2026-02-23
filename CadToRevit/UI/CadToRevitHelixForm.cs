using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Revit.DB;
using CadToRevit.Models;
using CadToRevit.Models.Mapping;
using CadToRevit.Models.Units;
using CadToRevit.Services;

namespace CadToRevit.UI
{
    public enum HelixWizardAction
    {
        Cancel,
        Analyze,
        Preview,
        CreateElements
    }

    public sealed class CadToRevitHelixForm : System.Windows.Forms.Form
    {
        private sealed class IdNameOption
        {
            public ElementId Id { get; set; }

            public string Name { get; set; }

            public override string ToString()
            {
                return Name ?? string.Empty;
            }
        }

        private readonly ComboBox _cmbDwgLink = new ComboBox();
        private readonly ComboBox _cmbLevel = new ComboBox();
        private readonly ComboBox _cmbUnit = new ComboBox();
        private readonly DataGridView _gridMapBoard = new DataGridView();
        private readonly Button _btnAnalyze = new Button();
        private readonly Button _btnAddLayerMapping = new Button();
        private readonly Button _btnPreview = new Button();
        private readonly Button _btnCreateElements = new Button();
        private readonly Button _btnCancel = new Button();
        private readonly Button _btnExportProfile = new Button();
        private readonly Button _btnImportProfile = new Button();
        private readonly CheckBox _chkJoinWalls = new CheckBox();
        private readonly VerticalDimensionSettings _verticalSettings;

        private readonly List<string> _layerOptions;
        private readonly List<string> _wallTypeNames;
        private readonly List<string> _columnTypeNames;
        private readonly List<string> _doorTypeNames;
        private readonly List<string> _windowTypeNames;
        private readonly List<Level> _levels;
        private readonly List<ParameterOption> _parameterOptions;

        public HelixWizardAction Action { get; private set; } = HelixWizardAction.Cancel;

        public CadToRevitHelixForm(
            IEnumerable<ImportInstance> dwgLinks,
            ElementId selectedDwgId,
            IEnumerable<Level> levels,
            ElementId selectedLevelId,
            SourceUnit selectedUnit,
            IEnumerable<string> wallTypeNames,
            IEnumerable<string> columnTypeNames,
            IEnumerable<string> doorTypeNames,
            IEnumerable<string> windowTypeNames,
            IEnumerable<ParameterOption> parameterOptions,
            IEnumerable<string> layerOptions,
            IEnumerable<MapRow> rows,
            bool joinWallsAfterCreate,
            VerticalDimensionSettings verticalSettings)
        {
            _levels = (levels ?? Enumerable.Empty<Level>()).ToList();
            _layerOptions = (layerOptions ?? Enumerable.Empty<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _wallTypeNames = (wallTypeNames ?? Enumerable.Empty<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _columnTypeNames = (columnTypeNames ?? Enumerable.Empty<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _doorTypeNames = (doorTypeNames ?? Enumerable.Empty<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _windowTypeNames = (windowTypeNames ?? Enumerable.Empty<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _parameterOptions = (parameterOptions ?? Enumerable.Empty<ParameterOption>()).ToList();

            BuildLayout();
            BindHeader(dwgLinks, selectedDwgId, _levels, selectedLevelId, selectedUnit);
            BuildGridColumns();
            LoadRows(rows);
            _chkJoinWalls.Checked = joinWallsAfterCreate;
            _verticalSettings = CloneVerticalSettings(verticalSettings ?? new VerticalDimensionSettings());
        }

        public ElementId SelectedDwgId
        {
            get
            {
                IdNameOption item = _cmbDwgLink.SelectedItem as IdNameOption;
                return item != null ? item.Id : ElementId.InvalidElementId;
            }
        }

        public ElementId SelectedLevelId
        {
            get
            {
                IdNameOption item = _cmbLevel.SelectedItem as IdNameOption;
                return item != null ? item.Id : ElementId.InvalidElementId;
            }
        }

        public SourceUnit SelectedUnit
        {
            get
            {
                object value = _cmbUnit.SelectedItem;
                if (value is SourceUnit)
                {
                    return (SourceUnit)value;
                }

                return SourceUnit.Auto;
            }
        }

        public bool JoinWallsAfterCreate
        {
            get { return _chkJoinWalls.Checked; }
        }

        public VerticalDimensionSettings VerticalSettings
        {
            get
            {
                return CloneVerticalSettings(_verticalSettings);
            }
        }

        public List<MapRow> GetMapRows()
        {
            List<MapRow> rows = new List<MapRow>();
            HashSet<string> dedupKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataGridViewRow row in _gridMapBoard.Rows)
            {
                if (row.IsNewRow)
                {
                    continue;
                }

                string rawLayer = row.Cells["colLayer"].Value == null ? string.Empty : row.Cells["colLayer"].Value.ToString();
                if (string.IsNullOrWhiteSpace(rawLayer))
                {
                    continue;
                }

                string categoryText = row.Cells["colCategory"].Value == null ? "Walls" : row.Cells["colCategory"].Value.ToString();
                MapCategory category = ParseCategory(categoryText);
                string dedupKey = rawLayer.Trim() + "|" + category.ToString();
                if (!dedupKeys.Add(dedupKey))
                {
                    continue;
                }

                string typeName = row.Cells["colType"].Value == null ? string.Empty : row.Cells["colType"].Value.ToString();
                AdvancedSettingsRow settings = CloneSettings(row.Tag as AdvancedSettingsRow);

                rows.Add(new MapRow
                {
                    RawLayerName = rawLayer,
                    Category = category,
                    RevitTypeName = typeName,
                    ExpectedWidthMm = settings.DoorExpectedWidthMm,
                    Settings = settings
                });
            }

            return rows;
        }

        public HashSet<string> GetPreviewRawLayers()
        {
            HashSet<string> layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_gridMapBoard.CurrentRow != null && !_gridMapBoard.CurrentRow.IsNewRow)
            {
                object value = _gridMapBoard.CurrentRow.Cells["colLayer"].Value;
                string layer = value == null ? string.Empty : value.ToString();
                if (!string.IsNullOrWhiteSpace(layer))
                {
                    layers.Add(layer);
                }
            }

            if (layers.Count > 0)
            {
                return layers;
            }

            foreach (MapRow row in GetMapRows())
            {
                if (!string.IsNullOrWhiteSpace(row.RawLayerName))
                {
                    layers.Add(row.RawLayerName);
                }
            }

            return layers;
        }

        private void BuildLayout()
        {
            Text = "CadToRevit - Helix Style Wizard (M9-3)";
            Width = 1360;
            Height = 900;
            MinimumSize = new System.Drawing.Size(1240, 780);
            StartPosition = FormStartPosition.CenterParent;

            Label lblDwg = new Label { Left = 16, Top = 20, Width = 90, Text = "DWG Link:" };
            _cmbDwgLink.Left = 110;
            _cmbDwgLink.Top = 16;
            _cmbDwgLink.Width = 420;
            _cmbDwgLink.DropDownStyle = ComboBoxStyle.DropDownList;

            Label lblLevel = new Label { Left = 550, Top = 20, Width = 60, Text = "Level:" };
            _cmbLevel.Left = 610;
            _cmbLevel.Top = 16;
            _cmbLevel.Width = 220;
            _cmbLevel.DropDownStyle = ComboBoxStyle.DropDownList;

            Label lblUnit = new Label { Left = 850, Top = 20, Width = 70, Text = "Unit:" };
            _cmbUnit.Left = 920;
            _cmbUnit.Top = 16;
            _cmbUnit.Width = 140;
            _cmbUnit.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbUnit.Items.Add(SourceUnit.Auto);
            _cmbUnit.Items.Add(SourceUnit.Feet);
            _cmbUnit.Items.Add(SourceUnit.Inch);
            _cmbUnit.Items.Add(SourceUnit.Millimeter);
            _cmbUnit.Items.Add(SourceUnit.Meter);

            _btnAnalyze.Text = "Analyze";
            _btnAnalyze.Left = 1080;
            _btnAnalyze.Top = 14;
            _btnAnalyze.Width = 120;
            _btnAnalyze.Height = 32;
            _btnAnalyze.Click += (s, e) =>
            {
                Action = HelixWizardAction.Analyze;
                DialogResult = DialogResult.OK;
                Close();
            };

            _gridMapBoard.Left = 16;
            _gridMapBoard.Top = 62;
            _gridMapBoard.Width = 1310;
            _gridMapBoard.Height = 700;
            _gridMapBoard.AllowUserToAddRows = false;
            _gridMapBoard.AllowUserToDeleteRows = false;
            _gridMapBoard.RowHeadersVisible = false;
            _gridMapBoard.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _gridMapBoard.EnableHeadersVisualStyles = false;
            _gridMapBoard.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
            _gridMapBoard.ColumnHeadersHeight = 36;
            _gridMapBoard.RowTemplate.Height = 34;
            _gridMapBoard.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _gridMapBoard.MultiSelect = false;
            _gridMapBoard.CellContentClick += OnGridCellContentClick;
            _gridMapBoard.CellValueChanged += OnGridCellValueChanged;
            _gridMapBoard.CurrentCellDirtyStateChanged += OnGridCurrentCellDirtyStateChanged;
            _gridMapBoard.DataError += (s, e) => { e.ThrowException = false; };

            _btnAddLayerMapping.Text = "+ Add Layer Mapping";
            _btnAddLayerMapping.Left = 16;
            _btnAddLayerMapping.Top = 774;
            _btnAddLayerMapping.Width = 190;
            _btnAddLayerMapping.Height = 34;
            _btnAddLayerMapping.Click += (s, e) => AddRow(null);

            _chkJoinWalls.Left = 230;
            _chkJoinWalls.Top = 780;
            _chkJoinWalls.Width = 230;
            _chkJoinWalls.Text = "Join Walls After Create";

            _btnPreview.Text = "Preview";
            _btnPreview.Left = 640;
            _btnPreview.Top = 774;
            _btnPreview.Width = 120;
            _btnPreview.Height = 34;
            _btnPreview.Click += (s, e) =>
            {
                Action = HelixWizardAction.Preview;
                DialogResult = DialogResult.OK;
                Close();
            };

            _btnCreateElements.Text = "Create Elements";
            _btnCreateElements.Left = 770;
            _btnCreateElements.Top = 774;
            _btnCreateElements.Width = 170;
            _btnCreateElements.Height = 34;
            _btnCreateElements.Click += (s, e) =>
            {
                Action = HelixWizardAction.CreateElements;
                DialogResult = DialogResult.OK;
                Close();
            };

            _btnCancel.Text = "Cancel";
            _btnCancel.Left = 1210;
            _btnCancel.Top = 774;
            _btnCancel.Width = 116;
            _btnCancel.Height = 34;
            _btnCancel.Click += (s, e) =>
            {
                Action = HelixWizardAction.Cancel;
                DialogResult = DialogResult.Cancel;
                Close();
            };

            _btnExportProfile.Text = "Export Profile";
            _btnExportProfile.Left = 950;
            _btnExportProfile.Top = 774;
            _btnExportProfile.Width = 120;
            _btnExportProfile.Height = 34;
            _btnExportProfile.Click += (s, e) =>
            {
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Filter = "JSON|*.json";
                    dlg.FileName = "layer_overrides_export.json";
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        LayerOverrideStoreService.ExportProfile(dlg.FileName, GetMapRows());
                    }
                }
            };

            _btnImportProfile.Text = "Import Profile";
            _btnImportProfile.Left = 1080;
            _btnImportProfile.Top = 774;
            _btnImportProfile.Width = 120;
            _btnImportProfile.Height = 34;
            _btnImportProfile.Click += (s, e) =>
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Filter = "JSON|*.json";
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        LayerOverrideStoreData imported = LayerOverrideStoreService.ImportProfileFull(dlg.FileName);
                        if ((imported.LayerOverrides == null || imported.LayerOverrides.Count == 0) &&
                            (imported.CategoryDefaults == null || imported.CategoryDefaults.Count == 0))
                        {
                            return;
                        }

                        foreach (DataGridViewRow gridRow in _gridMapBoard.Rows)
                        {
                            if (gridRow == null || gridRow.IsNewRow)
                            {
                                continue;
                            }

                            string layer = gridRow.Cells["colLayer"].Value == null ? string.Empty : gridRow.Cells["colLayer"].Value.ToString();
                            if (string.IsNullOrWhiteSpace(layer))
                            {
                                continue;
                            }

                            AdvancedSettingsRow settings;
                            if (imported.LayerOverrides != null &&
                                imported.LayerOverrides.TryGetValue(layer, out settings))
                            {
                                gridRow.Tag = CloneSettings(settings);
                                continue;
                            }

                            string categoryText = gridRow.Cells["colCategory"].Value == null ? "Walls" : gridRow.Cells["colCategory"].Value.ToString();
                            MapCategory category = ParseCategory(categoryText);
                            if (imported.CategoryDefaults != null &&
                                imported.CategoryDefaults.TryGetValue(category, out settings))
                            {
                                gridRow.Tag = CloneSettings(settings);
                            }
                        }
                    }
                }
            };

            Controls.Add(lblDwg);
            Controls.Add(_cmbDwgLink);
            Controls.Add(lblLevel);
            Controls.Add(_cmbLevel);
            Controls.Add(lblUnit);
            Controls.Add(_cmbUnit);
            Controls.Add(_btnAnalyze);
            Controls.Add(_gridMapBoard);
            Controls.Add(_btnAddLayerMapping);
            Controls.Add(_chkJoinWalls);
            Controls.Add(_btnPreview);
            Controls.Add(_btnCreateElements);
            Controls.Add(_btnExportProfile);
            Controls.Add(_btnImportProfile);
            Controls.Add(_btnCancel);
        }

        private void BindHeader(
            IEnumerable<ImportInstance> dwgLinks,
            ElementId selectedDwgId,
            IEnumerable<Level> levels,
            ElementId selectedLevelId,
            SourceUnit selectedUnit)
        {
            List<IdNameOption> dwgItems = (dwgLinks ?? Enumerable.Empty<ImportInstance>())
                .Select(x => new IdNameOption
                {
                    Id = x.Id,
                    Name = BuildImportDisplayName(x)
                })
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _cmbDwgLink.Items.AddRange(dwgItems.Cast<object>().ToArray());
            SelectComboById(_cmbDwgLink, selectedDwgId);
            if (_cmbDwgLink.SelectedIndex < 0 && _cmbDwgLink.Items.Count > 0)
            {
                _cmbDwgLink.SelectedIndex = 0;
            }

            List<IdNameOption> levelItems = (levels ?? Enumerable.Empty<Level>())
                .Select(x => new IdNameOption
                {
                    Id = x.Id,
                    Name = x.Name
                })
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _cmbLevel.Items.AddRange(levelItems.Cast<object>().ToArray());
            SelectComboById(_cmbLevel, selectedLevelId);
            if (_cmbLevel.SelectedIndex < 0 && _cmbLevel.Items.Count > 0)
            {
                _cmbLevel.SelectedIndex = 0;
            }

            _cmbUnit.SelectedItem = selectedUnit;
            if (_cmbUnit.SelectedIndex < 0)
            {
                _cmbUnit.SelectedItem = SourceUnit.Auto;
            }
        }

        private static string BuildImportDisplayName(ImportInstance importInstance)
        {
            if (importInstance == null)
            {
                return string.Empty;
            }

            string name = importInstance.Name;
            if (string.IsNullOrWhiteSpace(name))
            {
                return "ImportInstance " + importInstance.Id.IntegerValue;
            }

            return name;
        }

        private static void SelectComboById(ComboBox combo, ElementId id)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                IdNameOption item = combo.Items[i] as IdNameOption;
                if (item != null && item.Id != null && id != null && item.Id.IntegerValue == id.IntegerValue)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }

        private void BuildGridColumns()
        {
            _gridMapBoard.Columns.Clear();

            DataGridViewComboBoxColumn colLayer = new DataGridViewComboBoxColumn();
            colLayer.Name = "colLayer";
            colLayer.HeaderText = "Layer";
            colLayer.DataSource = _layerOptions.Count > 0 ? _layerOptions : new List<string> { string.Empty };

            DataGridViewComboBoxColumn colCategory = new DataGridViewComboBoxColumn();
            colCategory.Name = "colCategory";
            colCategory.HeaderText = "Category";
            colCategory.DataSource = new List<string> { "Walls", "Columns", "Doors", "Windows", "Floors" };

            DataGridViewComboBoxColumn colType = new DataGridViewComboBoxColumn();
            colType.Name = "colType";
            colType.HeaderText = "Family Type";
            colType.DataSource = new List<string> { string.Empty };

            DataGridViewButtonColumn colAdvanced = new DataGridViewButtonColumn();
            colAdvanced.Name = "colAdvanced";
            colAdvanced.HeaderText = "Settings";
            colAdvanced.Text = "⚙ Open";
            colAdvanced.FlatStyle = FlatStyle.Standard;
            colAdvanced.UseColumnTextForButtonValue = true;
            colAdvanced.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            colAdvanced.DefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(230, 242, 255);
            colAdvanced.DefaultCellStyle.SelectionBackColor = System.Drawing.Color.FromArgb(210, 230, 255);
            colAdvanced.DefaultCellStyle.ForeColor = System.Drawing.Color.Black;

            DataGridViewButtonColumn colDelete = new DataGridViewButtonColumn();
            colDelete.Name = "colDelete";
            colDelete.HeaderText = "Remove";
            colDelete.Text = "🗑 Delete";
            colDelete.FlatStyle = FlatStyle.Standard;
            colDelete.UseColumnTextForButtonValue = true;
            colDelete.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            colDelete.DefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(255, 234, 234);
            colDelete.DefaultCellStyle.SelectionBackColor = System.Drawing.Color.FromArgb(255, 214, 214);
            colDelete.DefaultCellStyle.ForeColor = System.Drawing.Color.Black;

            _gridMapBoard.Columns.Add(colLayer);
            _gridMapBoard.Columns.Add(colCategory);
            _gridMapBoard.Columns.Add(colType);
            _gridMapBoard.Columns.Add(colAdvanced);
            _gridMapBoard.Columns.Add(colDelete);
        }

        private void LoadRows(IEnumerable<MapRow> rows)
        {
            _gridMapBoard.Rows.Clear();
            List<MapRow> source = rows == null ? new List<MapRow>() : rows.ToList();
            if (source.Count == 0)
            {
                return;
            }

            foreach (MapRow row in source)
            {
                AddRow(row);
            }
        }

        private void AddRow(MapRow row)
        {
            int index = _gridMapBoard.Rows.Add();
            DataGridViewRow newRow = _gridMapBoard.Rows[index];

            string rawLayer = row != null ? row.RawLayerName : string.Empty;
            string category = row != null ? row.Category.ToString() : "Walls";
            string typeName = row != null ? row.RevitTypeName : string.Empty;

            newRow.Cells["colLayer"].Value = NormalizeLayer(rawLayer);
            newRow.Cells["colCategory"].Value = category;
            SetTypeCellOptions(newRow, ParseCategory(category), typeName);
            AdvancedSettingsRow settings = CloneSettings(row != null ? row.Settings : null);
            if (row != null && row.ExpectedWidthMm.HasValue && !settings.DoorExpectedWidthMm.HasValue)
            {
                settings.DoorExpectedWidthMm = row.ExpectedWidthMm;
            }

            newRow.Tag = settings;
        }

        private string NormalizeLayer(string layer)
        {
            if (string.IsNullOrWhiteSpace(layer))
            {
                return string.Empty;
            }

            string match = _layerOptions.FirstOrDefault(x => string.Equals(x, layer, StringComparison.OrdinalIgnoreCase));
            return match ?? string.Empty;
        }

        private static MapCategory ParseCategory(string value)
        {
            MapCategory category;
            if (Enum.TryParse(value, true, out category))
            {
                return category;
            }

            return MapCategory.Walls;
        }

        private void OnGridCurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (_gridMapBoard.IsCurrentCellDirty)
            {
                _gridMapBoard.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        }

        private void OnGridCellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }

            string columnName = _gridMapBoard.Columns[e.ColumnIndex].Name;
            if (!string.Equals(columnName, "colCategory", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            DataGridViewRow row = _gridMapBoard.Rows[e.RowIndex];
            string categoryText = row.Cells["colCategory"].Value == null ? "Walls" : row.Cells["colCategory"].Value.ToString();
            SetTypeCellOptions(row, ParseCategory(categoryText), null);
        }

        private void SetTypeCellOptions(DataGridViewRow row, MapCategory category, string preferredTypeName)
        {
            if (row == null)
            {
                return;
            }

            List<string> options = GetTypeOptionsForCategory(category);
            if (options.Count == 0)
            {
                options = new List<string> { string.Empty };
            }

            DataGridViewComboBoxCell typeCell = row.Cells["colType"] as DataGridViewComboBoxCell;
            if (typeCell == null)
            {
                return;
            }

            typeCell.DataSource = options;
            string selected = string.Empty;
            if (!string.IsNullOrWhiteSpace(preferredTypeName))
            {
                selected = options.FirstOrDefault(x => string.Equals(x, preferredTypeName, StringComparison.OrdinalIgnoreCase));
            }

            if (string.IsNullOrWhiteSpace(selected))
            {
                selected = options[0];
            }

            typeCell.Value = selected;
        }

        private List<string> GetTypeOptionsForCategory(MapCategory category)
        {
            switch (category)
            {
                case MapCategory.Doors:
                    return _doorTypeNames.Count > 0 ? _doorTypeNames : new List<string>();
                case MapCategory.Windows:
                    return _windowTypeNames.Count > 0 ? _windowTypeNames : new List<string>();
                case MapCategory.Columns:
                    return _columnTypeNames.Count > 0 ? _columnTypeNames : new List<string>();
                case MapCategory.Walls:
                case MapCategory.Floors:
                default:
                    return _wallTypeNames.Count > 0 ? _wallTypeNames : new List<string>();
            }
        }

        private void OnGridCellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }

            string name = _gridMapBoard.Columns[e.ColumnIndex].Name;
            if (string.Equals(name, "colDelete", StringComparison.OrdinalIgnoreCase))
            {
                _gridMapBoard.Rows.RemoveAt(e.RowIndex);
                return;
            }

            if (string.Equals(name, "colAdvanced", StringComparison.OrdinalIgnoreCase))
            {
                DataGridViewRow row = _gridMapBoard.Rows[e.RowIndex];
                AdvancedSettingsRow current = row.Tag as AdvancedSettingsRow;
                string categoryText = row.Cells["colCategory"].Value == null ? "Walls" : row.Cells["colCategory"].Value.ToString();
                MapCategory category = ParseCategory(categoryText);
                string rawLayer = row.Cells["colLayer"].Value == null ? string.Empty : row.Cells["colLayer"].Value.ToString();
                using (AdvancedSettingsForm form = new AdvancedSettingsForm(current, _parameterOptions, _levels, category, rawLayer))
                {
                    if (form.ShowDialog() == DialogResult.OK && form.Result != null)
                    {
                        row.Tag = CloneSettings(form.Result);
                    }
                }
            }
        }

        private static AdvancedSettingsRow CloneSettings(AdvancedSettingsRow source)
        {
            AdvancedSettingsRow target = new AdvancedSettingsRow();
            if (source == null)
            {
                return target;
            }

            JunctureSettings juncture = source.Juncture ?? new JunctureSettings();
            target.EnableLayerOverride = source.EnableLayerOverride;
            target.ApplyAsCategoryDefault = source.ApplyAsCategoryDefault;
            target.DoorExpectedWidthMm = source.DoorExpectedWidthMm;
            target.WallMinWallLengthMm = source.WallMinWallLengthMm;
            target.WallThicknessTolMm = source.WallThicknessTolMm;
            target.WallMaxWallThicknessMm = source.WallMaxWallThicknessMm;
            target.WallDefaultSingleWallThicknessMm = source.WallDefaultSingleWallThicknessMm;
            target.WallHeightMm = source.WallHeightMm;
            target.WallBaseOffsetMm = source.WallBaseOffsetMm;
            target.WallParallelAngleTolDeg = source.WallParallelAngleTolDeg;
            target.WallEndpointMergeTolMm = source.WallEndpointMergeTolMm;
            target.WallArcThicknessTolMm = source.WallArcThicknessTolMm;
            target.WallEndpointClusterTolMm = source.WallEndpointClusterTolMm;
            target.WallExtendSearchTolMm = source.WallExtendSearchTolMm;
            target.WallDuplicateTolMm = source.WallDuplicateTolMm;
            target.WallAngleSnapDeg = source.WallAngleSnapDeg;
            target.WallEnableOrthogonalSnap = source.WallEnableOrthogonalSnap;
            target.WallEnableExtendToIntersection = source.WallEnableExtendToIntersection;
            target.WallEnableEndpointClustering = source.WallEnableEndpointClustering;
            target.WallEnableDuplicateRemoval = source.WallEnableDuplicateRemoval;
            target.WallEnableExtendCollinear = source.WallEnableExtendCollinear;
            target.WallExtendCollinearTolMm = source.WallExtendCollinearTolMm;
            target.WallCollinearOffsetTolMm = source.WallCollinearOffsetTolMm;
            target.WallExtendProjectionTolMm = source.WallExtendProjectionTolMm;
            target.WallUseDirectionalClustering = source.WallUseDirectionalClustering;
            target.DoorHeightMm = source.DoorHeightMm;
            target.DoorPreferHeadHeight = source.DoorPreferHeadHeight;
            target.WindowHeightMm = source.WindowHeightMm;
            target.WindowSillHeightMm = source.WindowSillHeightMm;
            target.WindowUseSillPlusHeight = source.WindowUseSillPlusHeight;
            target.Juncture = new JunctureSettings
            {
                IgnoreSmallerThanMm = juncture.IgnoreSmallerThanMm,
                MinJunctureWidthMm = juncture.MinJunctureWidthMm,
                IgnoreLargerThanMm = juncture.IgnoreLargerThanMm,
                MaxJunctureWidthMm = juncture.MaxJunctureWidthMm
            };

            if (source.ParameterMappings != null)
            {
                foreach (ParameterMapping mapping in source.ParameterMappings)
                {
                    if (mapping == null)
                    {
                        continue;
                    }

                    target.ParameterMappings.Add(new ParameterMapping
                    {
                        ParameterName = mapping.ParameterName,
                        StorageType = mapping.StorageType,
                        Value = mapping.Value
                    });
                }
            }

            return target;
        }

        private static VerticalDimensionSettings CloneVerticalSettings(VerticalDimensionSettings settings)
        {
            if (settings == null)
            {
                return new VerticalDimensionSettings();
            }

            return new VerticalDimensionSettings
            {
                WallHeightMm = settings.WallHeightMm,
                WallBaseOffsetMm = settings.WallBaseOffsetMm,
                DoorHeightMm = settings.DoorHeightMm,
                PreferHeadHeightForDoor = settings.PreferHeadHeightForDoor,
                DoorHeadHeightMm = settings.DoorHeadHeightMm,
                WindowHeightMm = settings.WindowHeightMm,
                WindowSillHeightMm = settings.WindowSillHeightMm,
                WindowHeadHeightMm = settings.WindowHeadHeightMm,
                PreferSillPlusHeight = settings.PreferSillPlusHeight
            };
        }
    }
}
