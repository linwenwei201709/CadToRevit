using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Revit.DB;
using CadToRevit.Models.Mapping;
using CadToRevit.Models.Topology;
using CadToRevit.Services;
using WinPanel = System.Windows.Forms.Panel;

namespace CadToRevit.UI
{
    public sealed class AdvancedSettingsForm : System.Windows.Forms.Form
    {
        private sealed class LevelOption
        {
            public ElementId Id { get; set; }

            public string Name { get; set; }

            public override string ToString()
            {
                return Name ?? string.Empty;
            }
        }

        private readonly List<ParameterOption> _parameterOptions;
        private readonly List<LevelOption> _levelOptions;
        private readonly List<ParameterMapping> _mappings;
        private readonly MapCategory _category;
        private readonly string _rawLayerName;

        private readonly Label _lblLayerInfo = new Label();
        private readonly Label _lblCategoryInfo = new Label();
        private readonly CheckBox _chkEnableOverride = new CheckBox();
        private readonly CheckBox _chkCategoryDefault = new CheckBox();

        private readonly TabControl _tabs = new TabControl();
        private readonly TabPage _tabGeneral = new TabPage("普通模式");
        private readonly TabPage _tabExpert = new TabPage("专家模式");
        private readonly TabPage _tabRevit = new TabPage("Revit 参数");
        private readonly TabPage _tabDebug = new TabPage("调试信息");

        private readonly GroupBox _grpDoor = new GroupBox();
        private readonly GroupBox _grpWindow = new GroupBox();
        private readonly GroupBox _grpWallBasic = new GroupBox();
        private readonly GroupBox _grpWallExpert = new GroupBox();
        private readonly GroupBox _grpJuncture = new GroupBox();

        private readonly TextBox _txtDoorExpectedWidth = new TextBox();
        private readonly TextBox _txtDoorHeight = new TextBox();
        private readonly CheckBox _chkDoorPreferHeadHeight = new CheckBox();

        private readonly TextBox _txtWindowHeight = new TextBox();
        private readonly TextBox _txtWindowSillHeight = new TextBox();
        private readonly CheckBox _chkWindowUseSillPlusHeight = new CheckBox();

        private readonly TextBox _txtWallMinLength = new TextBox();
        private readonly TextBox _txtWallHeight = new TextBox();
        private readonly TextBox _txtWallBaseOffset = new TextBox();
        private readonly TextBox _txtWallThicknessTol = new TextBox();
        private readonly TextBox _txtWallMaxThickness = new TextBox();
        private readonly TextBox _txtWallDefaultSingleThickness = new TextBox();
        private readonly TextBox _txtWallParallelAngleTol = new TextBox();
        private readonly TextBox _txtWallEndpointMergeTol = new TextBox();
        private readonly TextBox _txtWallArcThicknessTol = new TextBox();

        private readonly TextBox _txtEndpointClusterTol = new TextBox();
        private readonly TextBox _txtExtendSearchTol = new TextBox();
        private readonly TextBox _txtDuplicateTol = new TextBox();
        private readonly TextBox _txtAngleSnapDeg = new TextBox();
        private readonly TextBox _txtExtendCollinearTol = new TextBox();
        private readonly TextBox _txtCollinearOffsetTol = new TextBox();
        private readonly TextBox _txtExtendProjectionTol = new TextBox();

        private readonly CheckBox _chkExtendToIntersection = new CheckBox();
        private readonly CheckBox _chkEndpointClustering = new CheckBox();
        private readonly CheckBox _chkDuplicateRemoval = new CheckBox();
        private readonly CheckBox _chkOrthogonalSnap = new CheckBox();
        private readonly CheckBox _chkExtendCollinear = new CheckBox();
        private readonly CheckBox _chkDirectionalClustering = new CheckBox();

        private readonly TextBox _txtIgnoreSmall = new TextBox();
        private readonly TextBox _txtMinWidth = new TextBox();
        private readonly TextBox _txtIgnoreLarge = new TextBox();
        private readonly TextBox _txtMaxWidth = new TextBox();

        private readonly ComboBox _cmbParam = new ComboBox();
        private readonly TextBox _txtValue = new TextBox();
        private readonly ComboBox _cmbLevelValue = new ComboBox();
        private readonly Button _btnAdd = new Button();
        private readonly DataGridView _grid = new DataGridView();

        private readonly TextBox _txtDebug = new TextBox();

        private readonly Button _btnApply = new Button();
        private readonly Button _btnOk = new Button();
        private readonly Button _btnCancel = new Button();

        public AdvancedSettingsRow Result { get; private set; }

        public AdvancedSettingsForm(
            AdvancedSettingsRow current,
            IEnumerable<ParameterOption> parameterOptions,
            IEnumerable<Level> levels,
            MapCategory category,
            string rawLayerName)
        {
            _category = category;
            _rawLayerName = rawLayerName ?? string.Empty;
            _parameterOptions = (parameterOptions ?? Enumerable.Empty<ParameterOption>())
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.ParameterName))
                .GroupBy(x => x.ParameterName, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.First())
                .OrderBy(x => x.ParameterName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _levelOptions = (levels ?? Enumerable.Empty<Level>())
                .Select(x => new LevelOption { Id = x.Id, Name = x.Name })
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _mappings = CloneMappings(current != null ? current.ParameterMappings : null);

            BuildLayout();
            BindValues(current);
            BindParameterOptions();
            ReloadGrid();
            UpdateCategoryUi();
            UpdateDebugInfo();
        }

        private void BuildLayout()
        {
            Text = "Layer Settings";
            Width = 980;
            Height = 780;
            MinimumSize = new System.Drawing.Size(900, 700);
            StartPosition = FormStartPosition.CenterParent;
            Font = new System.Drawing.Font("Segoe UI", 10F);

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Padding = new Padding(12);

            TableLayoutPanel top = new TableLayoutPanel();
            top.Dock = DockStyle.Top;
            top.Height = 92;
            top.ColumnCount = 2;
            top.RowCount = 1;
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));

            FlowLayoutPanel infoFlow = new FlowLayoutPanel();
            infoFlow.Dock = DockStyle.Fill;
            infoFlow.FlowDirection = FlowDirection.TopDown;
            infoFlow.WrapContents = false;
            infoFlow.AutoScroll = false;
            infoFlow.Padding = new Padding(4, 6, 0, 0);

            _lblLayerInfo.AutoSize = true;
            _lblLayerInfo.Text = "图层: " + _rawLayerName;

            _lblCategoryInfo.AutoSize = true;
            _lblCategoryInfo.Text = "类别: " + _category;

            infoFlow.Controls.Add(_lblLayerInfo);
            infoFlow.Controls.Add(_lblCategoryInfo);

            FlowLayoutPanel optionFlow = new FlowLayoutPanel();
            optionFlow.Dock = DockStyle.Fill;
            optionFlow.FlowDirection = FlowDirection.TopDown;
            optionFlow.WrapContents = false;
            optionFlow.AutoScroll = false;
            optionFlow.Padding = new Padding(8, 4, 0, 0);

            _chkEnableOverride.AutoSize = true;
            _chkEnableOverride.Text = "启用图层覆盖";
            _chkEnableOverride.Margin = new Padding(3, 2, 3, 2);

            _chkCategoryDefault.AutoSize = true;
            _chkCategoryDefault.Text = "设为类别默认";
            _chkCategoryDefault.Margin = new Padding(3, 6, 3, 2);

            optionFlow.Controls.Add(_chkEnableOverride);
            optionFlow.Controls.Add(_chkCategoryDefault);

            top.Controls.Add(infoFlow, 0, 0);
            top.Controls.Add(optionFlow, 1, 0);

            _tabs.Dock = DockStyle.Fill;
            _tabs.TabPages.Add(_tabGeneral);
            _tabs.TabPages.Add(_tabExpert);
            _tabs.TabPages.Add(_tabRevit);
            _tabs.TabPages.Add(_tabDebug);

            BuildGeneralTab();
            BuildExpertTab();
            BuildRevitTab();
            BuildDebugTab();

            FlowLayoutPanel footer = new FlowLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.FlowDirection = FlowDirection.RightToLeft;
            footer.AutoSize = true;
            footer.WrapContents = false;
            footer.Padding = new Padding(0, 8, 0, 0);

            _btnCancel.Text = "Cancel";
            _btnCancel.Width = 100;
            _btnCancel.Height = 32;
            _btnCancel.Click += (s, e) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            _btnOk.Text = "OK";
            _btnOk.Width = 100;
            _btnOk.Height = 32;
            _btnOk.Click += OnOk;

            _btnApply.Text = "Apply";
            _btnApply.Width = 100;
            _btnApply.Height = 32;
            _btnApply.Click += OnApply;

            footer.Controls.Add(_btnCancel);
            footer.Controls.Add(_btnOk);
            footer.Controls.Add(_btnApply);

            root.Controls.Add(top, 0, 0);
            root.Controls.Add(_tabs, 0, 1);
            root.Controls.Add(footer, 0, 2);
            Controls.Add(root);
        }

        private void BuildGeneralTab()
        {
            FlowLayoutPanel panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            _tabGeneral.Controls.Add(panel);

            _grpDoor.Text = "门参数";
            _grpDoor.AutoSize = true;
            _grpDoor.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpDoor.Width = 900;
            _grpDoor.Padding = new Padding(12);

            TableLayoutPanel doorTable = CreateFormTable();
            AddFieldRow(
                doorTable,
                "期望门宽 (DoorExpectedWidthMm)",
                _txtDoorExpectedWidth,
                "mm",
                "说明: 用于门候选宽度约束；为空时使用识别默认逻辑。建议 600~1200。");
            AddFieldRow(
                doorTable,
                "门高度 (DoorHeightMm)",
                _txtDoorHeight,
                "mm",
                "说明: 仅作用于当前门图层。");
            AddCheckRow(doorTable, _chkDoorPreferHeadHeight, "优先使用 Head Height");
            _grpDoor.Controls.Add(doorTable);

            _grpWindow.Text = "窗参数";
            _grpWindow.AutoSize = true;
            _grpWindow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpWindow.Width = 900;
            _grpWindow.Padding = new Padding(12);
            TableLayoutPanel winTable = CreateFormTable();
            AddFieldRow(winTable, "窗高度 (WindowHeightMm)", _txtWindowHeight, "mm", "说明: 仅作用于当前窗图层。");
            AddFieldRow(winTable, "窗台高度 (WindowSillHeightMm)", _txtWindowSillHeight, "mm", "说明: 当前窗图层的窗台标高。");
            AddCheckRow(winTable, _chkWindowUseSillPlusHeight, "使用窗台高度 + 窗高 推算 HeadHeight");
            _grpWindow.Controls.Add(winTable);

            _grpWallBasic.Text = "墙识别基础参数";
            _grpWallBasic.AutoSize = true;
            _grpWallBasic.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpWallBasic.Width = 900;
            _grpWallBasic.Padding = new Padding(12);

            TableLayoutPanel wallTable = CreateFormTable();
            AddFieldRow(wallTable, "墙高度 (WallHeightMm)", _txtWallHeight, "mm", "说明: 仅作用于当前墙图层。");
            AddFieldRow(wallTable, "墙底部偏移 (WallBaseOffsetMm)", _txtWallBaseOffset, "mm", "说明: 当前墙图层底部偏移。");
            AddFieldRow(wallTable, "最小墙段长度 (MinWallLengthMm)", _txtWallMinLength, "mm", "说明: 小于该长度的墙段将忽略。建议 200~1000。");
            AddFieldRow(wallTable, "墙厚匹配容差 (WallThicknessTolMm)", _txtWallThicknessTol, "mm", "说明: 双线墙厚度允许误差。建议 20~150。");
            AddFieldRow(wallTable, "最大允许墙厚 (MaxWallThicknessMm)", _txtWallMaxThickness, "mm", "说明: 超过该值不识别为墙。建议 300~600。");
            AddFieldRow(wallTable, "单线墙默认厚度 (DefaultSingleWallThicknessMm)", _txtWallDefaultSingleThickness, "mm", "说明: 仅影响单线墙，不影响双线墙。");
            AddFieldRow(wallTable, "平行判定角度容差 (ParallelAngleTolDeg)", _txtWallParallelAngleTol, "deg", "说明: 两线是否平行的角度误差。建议 1~5。");
            AddFieldRow(wallTable, "端点合并容差 (EndpointMergeTolMm)", _txtWallEndpointMergeTol, "mm", "说明: 端点距离小于该值时合并。建议 10~80。");
            AddFieldRow(wallTable, "弧墙厚度容差 (ArcThicknessTolMm)", _txtWallArcThicknessTol, "mm", "说明: 弧墙厚识别容差；无弧墙可留空。");
            _grpWallBasic.Controls.Add(wallTable);

            panel.Controls.Add(_grpWallBasic);
            panel.Controls.Add(_grpDoor);
            panel.Controls.Add(_grpWindow);
        }

        private void BuildExpertTab()
        {
            FlowLayoutPanel panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            _tabExpert.Controls.Add(panel);

            _grpWallExpert.Text = "高级拓扑处理设置（专家模式）";
            _grpWallExpert.AutoSize = true;
            _grpWallExpert.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpWallExpert.Width = 900;
            _grpWallExpert.Padding = new Padding(12);

            TableLayoutPanel table = CreateFormTable();
            AddFieldRow(table, "端点聚类容差 (EndpointClusterTolMm)", _txtEndpointClusterTol, "mm", "说明: 用于碎线端点聚类。建议 10~50。");
            AddFieldRow(table, "搜索交点距离 (ExtendSearchTolMm)", _txtExtendSearchTol, "mm", "说明: 延伸到交点的搜索范围。建议 20~120。");
            AddFieldRow(table, "重复线容差 (DuplicateTolMm)", _txtDuplicateTol, "mm", "说明: 重复线去重容差。建议 2~20。");
            AddFieldRow(table, "角度吸附容差 (AngleSnapDeg)", _txtAngleSnapDeg, "deg", "说明: 角度吸附阈值。建议 0.2~2。");
            AddFieldRow(table, "共线延伸容差 (ExtendCollinearTolMm)", _txtExtendCollinearTol, "mm", "说明: 共线修复关键参数。建议 80~300。");
            AddFieldRow(table, "共线偏移容差 (CollinearOffsetTolMm)", _txtCollinearOffsetTol, "mm", "说明: 判断共线偏移的容差。");
            AddFieldRow(table, "投影延伸容差 (ExtendProjectionTolMm)", _txtExtendProjectionTol, "mm", "说明: 延伸时投影容差。");

            AddCheckRow(table, _chkEndpointClustering, "启用端点聚类 (EnableEndpointClustering)");
            AddCheckRow(table, _chkExtendToIntersection, "延伸到交点 (EnableExtendToIntersection)");
            AddCheckRow(table, _chkDuplicateRemoval, "启用重复线去重 (EnableDuplicateRemoval)");
            AddCheckRow(table, _chkOrthogonalSnap, "启用正交吸附 (EnableOrthogonalSnap)");
            AddCheckRow(table, _chkExtendCollinear, "启用共线延伸 (EnableExtendCollinear)");
            AddCheckRow(table, _chkDirectionalClustering, "使用方向聚类 (UseDirectionalClustering)");

            _grpWallExpert.Controls.Add(table);

            _grpJuncture.Text = "连接修复参数";
            _grpJuncture.AutoSize = true;
            _grpJuncture.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpJuncture.Width = 900;
            _grpJuncture.Padding = new Padding(12);

            TableLayoutPanel juncture = CreateFormTable();
            AddFieldRow(juncture, "忽略小于 (IgnoreSmallerThanMm)", _txtIgnoreSmall, "mm", "说明: 小于该值的连接修复将忽略。");
            AddFieldRow(juncture, "最小连接宽度 (MinJunctureWidthMm)", _txtMinWidth, "mm", "说明: 连接最小宽度阈值。");
            AddFieldRow(juncture, "忽略大于 (IgnoreLargerThanMm)", _txtIgnoreLarge, "mm", "说明: 大于该值的连接修复将忽略。");
            AddFieldRow(juncture, "最大连接宽度 (MaxJunctureWidthMm)", _txtMaxWidth, "mm", "说明: 连接最大宽度阈值。");
            _grpJuncture.Controls.Add(juncture);

            panel.Controls.Add(_grpJuncture);
            panel.Controls.Add(_grpWallExpert);
        }

        private void BuildRevitTab()
        {
            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 2;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.Padding = new Padding(10);

            WinPanel top = new WinPanel { Dock = DockStyle.Top, Height = 40 };
            Label lblParam = new Label { Left = 0, Top = 10, Width = 170, Text = "选择参数" };
            _cmbParam.Left = 170;
            _cmbParam.Top = 6;
            _cmbParam.Width = 260;
            _cmbParam.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbParam.SelectedIndexChanged += (s, e) => RefreshValueEditor();

            Label lblValue = new Label { Left = 440, Top = 10, Width = 60, Text = "值" };
            _txtValue.Left = 500;
            _txtValue.Top = 6;
            _txtValue.Width = 220;

            _cmbLevelValue.Left = 500;
            _cmbLevelValue.Top = 6;
            _cmbLevelValue.Width = 220;
            _cmbLevelValue.DropDownStyle = ComboBoxStyle.DropDownList;

            _btnAdd.Text = "Add";
            _btnAdd.Left = 730;
            _btnAdd.Top = 6;
            _btnAdd.Width = 90;
            _btnAdd.Height = 28;
            _btnAdd.Click += OnAddMapping;

            top.Controls.Add(lblParam);
            top.Controls.Add(_cmbParam);
            top.Controls.Add(lblValue);
            top.Controls.Add(_txtValue);
            top.Controls.Add(_cmbLevelValue);
            top.Controls.Add(_btnAdd);

            _grid.Dock = DockStyle.Fill;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.RowHeadersVisible = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.EnableHeadersVisualStyles = false;
            _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
            _grid.ColumnHeadersHeight = 34;
            _grid.RowTemplate.Height = 32;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.CellContentClick += OnGridCellContentClick;
            _grid.Columns.Add("colParam", "Parameter");
            _grid.Columns.Add("colType", "StorageType");
            _grid.Columns.Add("colValue", "Value");
            DataGridViewButtonColumn colDelete = new DataGridViewButtonColumn();
            colDelete.Name = "colDelete";
            colDelete.HeaderText = "Delete";
            colDelete.Text = "Delete";
            colDelete.UseColumnTextForButtonValue = true;
            _grid.Columns.Add(colDelete);

            layout.Controls.Add(top, 0, 0);
            layout.Controls.Add(_grid, 0, 1);
            _tabRevit.Controls.Add(layout);
        }

        private void BuildDebugTab()
        {
            _txtDebug.Dock = DockStyle.Fill;
            _txtDebug.Multiline = true;
            _txtDebug.ReadOnly = true;
            _txtDebug.ScrollBars = ScrollBars.Vertical;
            _txtDebug.Font = new System.Drawing.Font("Consolas", 10F);
            _tabDebug.Padding = new Padding(10);
            _tabDebug.Controls.Add(_txtDebug);
        }

        private static TableLayoutPanel CreateFormTable()
        {
            TableLayoutPanel table = new TableLayoutPanel();
            table.Dock = DockStyle.Fill;
            table.AutoSize = true;
            table.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            table.ColumnCount = 3;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 330F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            return table;
        }

        private static void AddFieldRow(TableLayoutPanel table, string name, TextBox input, string unit, string desc)
        {
            int row = table.RowCount;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowCount += 2;

            Label lbl = new Label();
            lbl.Text = name;
            lbl.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            lbl.Dock = DockStyle.Fill;
            lbl.AutoSize = true;

            input.Dock = DockStyle.Left;
            input.Width = 150;

            Label lblUnit = new Label();
            lblUnit.Text = unit;
            lblUnit.AutoSize = true;
            lblUnit.Dock = DockStyle.Left;
            lblUnit.Padding = new Padding(8, 6, 0, 0);

            Label lblDesc = new Label();
            lblDesc.Text = desc;
            lblDesc.AutoSize = true;
            lblDesc.Dock = DockStyle.Fill;
            lblDesc.ForeColor = System.Drawing.Color.DimGray;
            lblDesc.Padding = new Padding(8, 0, 0, 8);

            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(input, 1, row);
            table.Controls.Add(lblUnit, 2, row);
            table.Controls.Add(lblDesc, 0, row + 1);
            table.SetColumnSpan(lblDesc, 3);
        }

        private static void AddCheckRow(TableLayoutPanel table, CheckBox check, string text)
        {
            int row = table.RowCount;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowCount += 1;
            check.Text = text;
            check.AutoSize = true;
            check.Dock = DockStyle.Left;
            check.Margin = new Padding(335, 4, 0, 4);
            table.Controls.Add(check, 0, row);
            table.SetColumnSpan(check, 3);
        }

        private void BindValues(AdvancedSettingsRow current)
        {
            WallRecognitionConfig cfg = WallRecognitionConfigProvider.Load();
            TopologySettings topo = cfg != null && cfg.Topology != null ? cfg.Topology : new TopologySettings();
            JunctureSettings juncture = current != null && current.Juncture != null ? current.Juncture : new JunctureSettings();
            _chkEnableOverride.Checked = current != null && current.EnableLayerOverride;
            _chkCategoryDefault.Checked = current != null && current.ApplyAsCategoryDefault;

            _txtDoorExpectedWidth.Text = Format(current != null ? current.DoorExpectedWidthMm : null);
            _txtDoorHeight.Text = Format(Coalesce(current != null ? current.DoorHeightMm : null, 2100.0));
            _chkDoorPreferHeadHeight.Checked = Coalesce(current != null ? current.DoorPreferHeadHeight : null, true);

            _txtWindowHeight.Text = Format(Coalesce(current != null ? current.WindowHeightMm : null, 1500.0));
            _txtWindowSillHeight.Text = Format(Coalesce(current != null ? current.WindowSillHeightMm : null, 900.0));
            _chkWindowUseSillPlusHeight.Checked = Coalesce(current != null ? current.WindowUseSillPlusHeight : null, true);

            _txtWallHeight.Text = Format(Coalesce(current != null ? current.WallHeightMm : null, 3000.0));
            _txtWallBaseOffset.Text = Format(Coalesce(current != null ? current.WallBaseOffsetMm : null, 0.0));

            _txtWallMinLength.Text = Format(Coalesce(current != null ? current.WallMinWallLengthMm : null, cfg != null ? cfg.MinWallLengthMm : 1500.0));
            _txtWallThicknessTol.Text = Format(Coalesce(current != null ? current.WallThicknessTolMm : null, cfg != null ? cfg.WallThicknessTolMm : 20.0));
            _txtWallMaxThickness.Text = Format(Coalesce(current != null ? current.WallMaxWallThicknessMm : null, cfg != null ? cfg.MaxWallThicknessMm : 500.0));
            _txtWallDefaultSingleThickness.Text = Format(Coalesce(current != null ? current.WallDefaultSingleWallThicknessMm : null, cfg != null ? cfg.DefaultSingleWallThicknessMm : 200.0));
            _txtWallParallelAngleTol.Text = Format(Coalesce(current != null ? current.WallParallelAngleTolDeg : null, cfg != null ? cfg.ParallelAngleTolDeg : 2.0));
            _txtWallEndpointMergeTol.Text = Format(Coalesce(current != null ? current.WallEndpointMergeTolMm : null, cfg != null ? cfg.EndpointMergeTolMm : 50.0));
            _txtWallArcThicknessTol.Text = Format(Coalesce(current != null ? current.WallArcThicknessTolMm : null, cfg != null ? cfg.ArcThicknessTolMm : 20.0));

            _txtEndpointClusterTol.Text = Format(Coalesce(current != null ? current.WallEndpointClusterTolMm : null, topo.EndpointClusterTolMm));
            _txtExtendSearchTol.Text = Format(Coalesce(current != null ? current.WallExtendSearchTolMm : null, topo.ExtendSearchTolMm));
            _txtDuplicateTol.Text = Format(Coalesce(current != null ? current.WallDuplicateTolMm : null, topo.DuplicateTolMm));
            _txtAngleSnapDeg.Text = Format(Coalesce(current != null ? current.WallAngleSnapDeg : null, topo.AngleSnapDeg));
            _txtExtendCollinearTol.Text = Format(Coalesce(current != null ? current.WallExtendCollinearTolMm : null, topo.ExtendCollinearTolMm));
            _txtCollinearOffsetTol.Text = Format(Coalesce(current != null ? current.WallCollinearOffsetTolMm : null, topo.CollinearOffsetTolMm));
            _txtExtendProjectionTol.Text = Format(Coalesce(current != null ? current.WallExtendProjectionTolMm : null, topo.ExtendProjectionTolMm));

            _chkExtendToIntersection.Checked = Coalesce(current != null ? current.WallEnableExtendToIntersection : null, topo.EnableExtendToIntersection);
            _chkEndpointClustering.Checked = Coalesce(current != null ? current.WallEnableEndpointClustering : null, topo.EnableEndpointClustering);
            _chkDuplicateRemoval.Checked = Coalesce(current != null ? current.WallEnableDuplicateRemoval : null, topo.EnableDuplicateRemoval);
            _chkOrthogonalSnap.Checked = Coalesce(current != null ? current.WallEnableOrthogonalSnap : null, topo.EnableOrthogonalSnap);
            _chkExtendCollinear.Checked = Coalesce(current != null ? current.WallEnableExtendCollinear : null, topo.EnableExtendCollinear);
            _chkDirectionalClustering.Checked = Coalesce(current != null ? current.WallUseDirectionalClustering : null, topo.UseDirectionalClustering);

            _txtIgnoreSmall.Text = juncture.IgnoreSmallerThanMm.ToString("F2");
            _txtMinWidth.Text = juncture.MinJunctureWidthMm.ToString("F2");
            _txtIgnoreLarge.Text = juncture.IgnoreLargerThanMm.ToString("F2");
            _txtMaxWidth.Text = juncture.MaxJunctureWidthMm.ToString("F2");
        }

        private void UpdateCategoryUi()
        {
            bool isWall = _category == MapCategory.Walls;
            bool isDoor = _category == MapCategory.Doors;
            bool isWindow = _category == MapCategory.Windows;

            _grpDoor.Visible = isDoor;
            _grpWindow.Visible = isWindow;
            _grpWallBasic.Visible = isWall;
            _grpWallExpert.Visible = isWall;
            _grpJuncture.Visible = isWall;

            _tabExpert.Enabled = isWall;
            _chkCategoryDefault.Enabled = isWall || isDoor || _category == MapCategory.Windows;
        }

        private void UpdateDebugInfo()
        {
            string logRoot = @"D:\EMSDRevitPlugs\Solution\CadToRevit\CadToRevit\LOG";
            _txtDebug.Text =
                "Layer: " + _rawLayerName + Environment.NewLine +
                "Category: " + _category + Environment.NewLine +
                "" + Environment.NewLine +
                "调试日志目录:" + Environment.NewLine +
                logRoot + Environment.NewLine +
                "" + Environment.NewLine +
                "说明:" + Environment.NewLine +
                "1) Analyze/Create 后会在 LOG 目录生成诊断文件。" + Environment.NewLine +
                "2) 墙统计查看: mvp1_wall_diag_*.json / *.txt" + Environment.NewLine +
                "3) 实时调试查看: mvp1_debug_YYYYMMDD.log";
        }

        private void BindParameterOptions()
        {
            _cmbParam.Items.Clear();
            foreach (ParameterOption option in _parameterOptions)
            {
                _cmbParam.Items.Add(option.ParameterName);
            }

            if (_cmbParam.Items.Count > 0)
            {
                _cmbParam.SelectedIndex = 0;
            }

            _cmbLevelValue.Items.Clear();
            foreach (LevelOption level in _levelOptions)
            {
                _cmbLevelValue.Items.Add(level);
            }

            if (_cmbLevelValue.Items.Count > 0)
            {
                _cmbLevelValue.SelectedIndex = 0;
            }

            RefreshValueEditor();
        }

        private void RefreshValueEditor()
        {
            ParameterOption option = GetSelectedOption();
            bool useLevelCombo = option != null && option.IsLevelElementId;
            _cmbLevelValue.Visible = useLevelCombo;
            _txtValue.Visible = !useLevelCombo;
        }

        private ParameterOption GetSelectedOption()
        {
            string name = _cmbParam.SelectedItem == null ? string.Empty : _cmbParam.SelectedItem.ToString();
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            return _parameterOptions.FirstOrDefault(x => string.Equals(x.ParameterName, name, StringComparison.OrdinalIgnoreCase));
        }

        private void OnAddMapping(object sender, EventArgs e)
        {
            ParameterOption option = GetSelectedOption();
            if (option == null)
            {
                MessageBox.Show("Please select a parameter.", "Layer Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            object value;
            if (option.IsLevelElementId)
            {
                LevelOption level = _cmbLevelValue.SelectedItem as LevelOption;
                if (level == null || string.IsNullOrWhiteSpace(level.Name))
                {
                    MessageBox.Show("Please select a level.", "Layer Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                value = level.Name;
            }
            else
            {
                string text = _txtValue.Text == null ? string.Empty : _txtValue.Text.Trim();
                if (string.IsNullOrWhiteSpace(text))
                {
                    MessageBox.Show("Please enter value.", "Layer Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                value = text;
            }

            _mappings.Add(new ParameterMapping
            {
                ParameterName = option.ParameterName,
                StorageType = option.StorageType,
                Value = value
            });
            ReloadGrid();
            _txtValue.Text = string.Empty;
        }

        private void ReloadGrid()
        {
            _grid.Rows.Clear();
            for (int i = 0; i < _mappings.Count; i++)
            {
                ParameterMapping mapping = _mappings[i];
                string valueText = mapping.Value == null ? string.Empty : mapping.Value.ToString();
                _grid.Rows.Add(mapping.ParameterName, mapping.StorageType, valueText);
            }
        }

        private void OnGridCellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }

            string name = _grid.Columns[e.ColumnIndex].Name;
            if (!string.Equals(name, "colDelete", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (e.RowIndex >= 0 && e.RowIndex < _mappings.Count)
            {
                _mappings.RemoveAt(e.RowIndex);
                ReloadGrid();
            }
        }

        private void OnApply(object sender, EventArgs e)
        {
            AdvancedSettingsRow parsed;
            string error;
            if (!TryBuildResult(out parsed, out error))
            {
                MessageBox.Show(error, "Layer Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Result = parsed;
        }

        private void OnOk(object sender, EventArgs e)
        {
            AdvancedSettingsRow parsed;
            string error;
            if (!TryBuildResult(out parsed, out error))
            {
                MessageBox.Show(error, "Layer Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Result = parsed;
            DialogResult = DialogResult.OK;
            Close();
        }

        private bool TryBuildResult(out AdvancedSettingsRow result, out string error)
        {
            result = null;
            error = string.Empty;

            double ignoreSmall;
            double minWidth;
            double ignoreLarge;
            double maxWidth;
            if (!double.TryParse(_txtIgnoreSmall.Text, out ignoreSmall) ||
                !double.TryParse(_txtMinWidth.Text, out minWidth) ||
                !double.TryParse(_txtIgnoreLarge.Text, out ignoreLarge) ||
                !double.TryParse(_txtMaxWidth.Text, out maxWidth))
            {
                error = "连接修复参数必须为数字。";
                return false;
            }

            result = new AdvancedSettingsRow
            {
                EnableLayerOverride = _chkEnableOverride.Checked,
                ApplyAsCategoryDefault = _chkCategoryDefault.Checked,
                DoorExpectedWidthMm = ParseNullable(_txtDoorExpectedWidth.Text),
                DoorHeightMm = ParseNullable(_txtDoorHeight.Text),
                DoorPreferHeadHeight = _chkDoorPreferHeadHeight.Checked,
                WindowHeightMm = ParseNullable(_txtWindowHeight.Text),
                WindowSillHeightMm = ParseNullable(_txtWindowSillHeight.Text),
                WindowUseSillPlusHeight = _chkWindowUseSillPlusHeight.Checked,
                WallHeightMm = ParseNullable(_txtWallHeight.Text),
                WallBaseOffsetMm = ParseNullable(_txtWallBaseOffset.Text),
                WallMinWallLengthMm = ParseNullable(_txtWallMinLength.Text),
                WallThicknessTolMm = ParseNullable(_txtWallThicknessTol.Text),
                WallMaxWallThicknessMm = ParseNullable(_txtWallMaxThickness.Text),
                WallDefaultSingleWallThicknessMm = ParseNullable(_txtWallDefaultSingleThickness.Text),
                WallParallelAngleTolDeg = ParseNullable(_txtWallParallelAngleTol.Text),
                WallEndpointMergeTolMm = ParseNullable(_txtWallEndpointMergeTol.Text),
                WallArcThicknessTolMm = ParseNullable(_txtWallArcThicknessTol.Text),
                WallEndpointClusterTolMm = ParseNullable(_txtEndpointClusterTol.Text),
                WallExtendSearchTolMm = ParseNullable(_txtExtendSearchTol.Text),
                WallDuplicateTolMm = ParseNullable(_txtDuplicateTol.Text),
                WallAngleSnapDeg = ParseNullable(_txtAngleSnapDeg.Text),
                WallEnableOrthogonalSnap = _chkOrthogonalSnap.Checked,
                WallEnableExtendToIntersection = _chkExtendToIntersection.Checked,
                WallEnableEndpointClustering = _chkEndpointClustering.Checked,
                WallEnableDuplicateRemoval = _chkDuplicateRemoval.Checked,
                WallEnableExtendCollinear = _chkExtendCollinear.Checked,
                WallExtendCollinearTolMm = ParseNullable(_txtExtendCollinearTol.Text),
                WallCollinearOffsetTolMm = ParseNullable(_txtCollinearOffsetTol.Text),
                WallExtendProjectionTolMm = ParseNullable(_txtExtendProjectionTol.Text),
                WallUseDirectionalClustering = _chkDirectionalClustering.Checked,
                Juncture = new JunctureSettings
                {
                    IgnoreSmallerThanMm = ignoreSmall,
                    MinJunctureWidthMm = minWidth,
                    IgnoreLargerThanMm = ignoreLarge,
                    MaxJunctureWidthMm = maxWidth
                },
                ParameterMappings = CloneMappings(_mappings)
            };

            return true;
        }

        private static double? ParseNullable(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            double value;
            if (!double.TryParse(text.Trim(), out value))
            {
                return null;
            }

            return value;
        }

        private static double Coalesce(double? preferred, double fallback)
        {
            return preferred.HasValue ? preferred.Value : fallback;
        }

        private static bool Coalesce(bool? preferred, bool fallback)
        {
            return preferred.HasValue ? preferred.Value : fallback;
        }

        private static string Format(double? value)
        {
            return value.HasValue ? value.Value.ToString("F2") : string.Empty;
        }

        private static List<ParameterMapping> CloneMappings(List<ParameterMapping> source)
        {
            List<ParameterMapping> result = new List<ParameterMapping>();
            if (source == null)
            {
                return result;
            }

            foreach (ParameterMapping mapping in source)
            {
                if (mapping == null || string.IsNullOrWhiteSpace(mapping.ParameterName))
                {
                    continue;
                }

                result.Add(new ParameterMapping
                {
                    ParameterName = mapping.ParameterName,
                    StorageType = mapping.StorageType,
                    Value = mapping.Value
                });
            }

            return result;
        }
    }
}
