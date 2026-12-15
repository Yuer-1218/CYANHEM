using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Diagnostics;
using System.Xml;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CYANHEM;

public sealed class SessionRow
{
    public Session Session { get; set; }
    public string Title { get { return Session.Title(); } }
    public string Caption { get { return I18n.IsZh
        ? Session.Phase()+" · 第 "+Session.Round+" 轮 · "+Session.Messages.Count+" 条消息"
        : Session.Phase()+" · Round "+Session.Round+" · "+Session.Messages.Count+" msgs"; } }
}

public sealed partial class MainWindow : Window
{
    static readonly string[] LensKeys = { "Functional", "Architecture", "Testing", "UI", "Regression" };
    readonly Archive _archive;
    readonly List<Session> _sessions;
    readonly string _settingsPath;
    ListBox _list;
    ItemsControl _messages;
    ScrollViewer _scroll;
    TextBox _composer;
    TextBlock _heading, _directory, _state, _phase, _round, _plan, _review, _report, _hint;
    System.Windows.Shapes.Ellipse _dot;
    Button _runButton, _pauseButton, _newButton, _openButton, _exportButton, _sendButton;
    Button _settingsButton, _demoButton, _langButton;
    Button _olderButton;
    int _historySize=60;
    TextBox _goalBox;
    TextBlock _newInfo, _pickedPath, _elapsed, _mode;
    string _project;
    readonly Stopwatch _watch=new();
    readonly DispatcherTimer _timer=new() { Interval=TimeSpan.FromSeconds(1) };
    Window _layoutWindow;
    Session _selected;
    CancellationTokenSource _cancel;
    bool _refreshing;
    bool _closing;
    bool _starting;
    bool _syncingPair;
    int _minutes=480;
    int _callBudget;
    bool _approveDefault=true;
    bool _approveToolsDefault = Defaults.Auto;
    bool _demoDefault;
    int _limit = 12, _timeout = 45, _hours = 8;
    string _primaryDefault="Codex", _secondaryDefault="Antigravity";
    string _codexModel="", _agyModel="", _deepSeekModel=DeepSeekConfig.DefaultModel;
    string _deepSeekBaseUrl=DeepSeekConfig.DefaultBaseUrl, _deepSeekKeyProtected="";
    string _language=I18n.English;
    ComboBox _primaryBox, _secondaryBox;

    static string Home { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Defaults.Auto?"CYANHEM-Personal":"CYANHEM"); } }
    static Brush BrushOf(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
    static int Bound(int value, int minimum, int maximum) { return Math.Max(minimum,Math.Min(maximum,value)); }
    static string FormatClock(TimeSpan span) { return ((int)span.TotalHours).ToString("00")+":"+span.ToString(@"mm\:ss"); }

    public MainWindow(string testHome=null) : base()
    {
        InitializeComponent();
        string root=testHome??Home;
        _settingsPath = Path.Combine(root,"settings.json");
        try
        {
            Directory.CreateDirectory(root);
            LoadSettings();
            I18n.Lang=_language;
            _archive = new Archive(Path.Combine(root,"sessions"));
            _sessions = _archive.List();
        }
        catch (Exception error)
        {
            MessageBox.Show(I18n.T("Local archive could not be opened.\n\n","本地存档暂时无法打开。\n\n") + Safe(error), "CYANHEM", MessageBoxButton.OK, MessageBoxImage.Warning);
            _archive = new Archive(Path.Combine(Path.GetTempPath(),"CYANHEM-session-backup"));
            _sessions = _archive.List();
        }
        ((TextBox)ControlNamed("Minutes")).Text=_minutes.ToString();
        ((CheckBox)ControlNamed("Gate")).IsChecked=_approveDefault;
        ((Button)ControlNamed("HistoryTools")).Click+=(_,_)=>ProjectHistory();
        var pointsBox=(CheckBox)ControlNamed("Points");
        var pointsWarn=(TextBlock)ControlNamed("PointsWarning");
        pointsBox.Click+=(_,_)=>{ pointsWarn.Foreground=BrushOf(pointsBox.IsChecked==true?"#F1AD71":"#91A1AF"); };
        _primaryBox=(ComboBox)ControlNamed("PrimaryModel");
        _secondaryBox=(ComboBox)ControlNamed("SecondaryModel");
        _primaryBox.ItemsSource=Session.Providers;
        _secondaryBox.ItemsSource=Session.Providers;
        _syncingPair=true;
        _primaryBox.SelectedItem=_primaryDefault;
        _secondaryBox.SelectedItem=_secondaryDefault;
        _syncingPair=false;
        _primaryBox.SelectionChanged+=(_,_)=>OnPairChanged(true);
        _secondaryBox.SelectionChanged+=(_,_)=>OnPairChanged(false);
        ((Button)ControlNamed("SwapModelsButton")).Click+=(_,_)=>SwapPair();
        Hook();
        ApplyLanguage();
        Populate();
        if (_sessions.Count > 0) _list.SelectedIndex = 0;
        else RefreshScreen();
    }

    void InitializeComponent()
    {
        _layoutWindow=(Window)XamlReader.Load(XmlReader.Create(new StringReader(Layout.Xaml)));
        Title=_layoutWindow.Title;
        var area=SystemParameters.WorkArea;
        MinWidth=Math.Min(1080,area.Width);
        MinHeight=Math.Min(600,area.Height);
        Width=Math.Min(1420,area.Width*0.95);
        Height=Math.Min(880,area.Height*0.94);
        WindowStartupLocation=_layoutWindow.WindowStartupLocation;
        Background=_layoutWindow.Background;
        Foreground=_layoutWindow.Foreground;
        FontFamily=_layoutWindow.FontFamily;
        FontSize=_layoutWindow.FontSize;
        UseLayoutRounding=true;
        foreach(DictionaryEntry resource in _layoutWindow.Resources)
            Resources.Add(resource.Key,resource.Value);
        object Find(string name) { return _layoutWindow.FindName(name); }
        object visual=_layoutWindow.Content;
        _layoutWindow.Content=null;
        Content=visual;
        _list = (ListBox)Find("SessionList");
        _messages = (ItemsControl)Find("Messages");
        _scroll = (ScrollViewer)Find("ConversationScroll");
        _composer = (TextBox)Find("Composer");
        _heading = (TextBlock)Find("Heading");
        _directory = (TextBlock)Find("DirectoryLine");
        _state = (TextBlock)Find("StateText");
        _phase = (TextBlock)Find("PhaseText");
        _round = (TextBlock)Find("RoundText");
        _plan = (TextBlock)Find("PlanText");
        _review = (TextBlock)Find("ReviewText");
        _report = (TextBlock)Find("ReportText");
        _hint = (TextBlock)Find("ComposerHint");
        _dot = (System.Windows.Shapes.Ellipse)Find("StateDot");
        _runButton = (Button)Find("RunButton");
        _pauseButton = (Button)Find("PauseButton");
        _newButton = (Button)Find("NewButton");
        _openButton = (Button)Find("OpenFolderButton");
        _exportButton = (Button)Find("ExportButton");
        _sendButton = (Button)Find("SendButton");
        _settingsButton=(Button)Find("SettingsButton");
        _demoButton=(Button)Find("DemoButton");
        _langButton=(Button)Find("LangButton");
        _olderButton=(Button)Find("OlderButton");
        _olderButton.Click+=(_,_) =>
        {
            if(_selected==null)return;
            double before=_scroll.ExtentHeight;
            _historySize+=60;
            ShowHistory();
            _scroll.UpdateLayout();
            _scroll.ScrollToVerticalOffset(Math.Max(0,_scroll.ExtentHeight-before));
        };
        _goalBox=(TextBox)Find("GoalBox");
        _newInfo=(TextBlock)Find("NewInfo");
        _pickedPath=(TextBlock)Find("PickedPath");
        _elapsed=(TextBlock)Find("ElapsedText");
        _mode=(TextBlock)Find("ModeText");
        _state.TextWrapping=TextWrapping.Wrap;
        _state.MaxWidth=217;
        _round.TextWrapping=TextWrapping.Wrap;
        _hint.TextWrapping=TextWrapping.Wrap;
        _hint.Margin=new Thickness(0,0,8,0);
        ((Button)Find("PickButton")).Click+=(_,_)=>PickProject();
        ((Button)Find("CreateButton")).Click+=(_,_)=>Create();
        _list.SelectionChanged += (_,_) => { if (!_refreshing && _list.SelectedItem is SessionRow row) Select(row.Session); };
        _messages.ItemTemplate = (DataTemplate)XamlReader.Parse(
            "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>"
            +"<Border Background='#151921' BorderBrush='#252A35' BorderThickness='1' CornerRadius='10' Padding='14' Margin='0,0,0,11'>"
            +"<StackPanel><DockPanel Margin='0,0,0,8'><TextBlock DockPanel.Dock='Right' Text='{Binding Stamp}' Foreground='#949EB2' FontSize='11'/><TextBlock Text='{Binding Role}' Foreground='{Binding Color}' FontWeight='SemiBold' FontSize='13' Margin='0,0,8,0'/>"
            +"<TextBlock Text='{Binding Label}' Foreground='#A0A8B9' FontSize='12'/></DockPanel>"
            +"<TextBox Text='{Binding Body,Mode=OneWay}' IsReadOnly='True' Foreground='#DFE3EB' Background='Transparent' BorderThickness='0' Padding='0' TextWrapping='Wrap' FontSize='14' TextBlock.LineHeight='22' /></StackPanel>"
            +"</Border></DataTemplate>");
        _list.ItemTemplate = (DataTemplate)XamlReader.Parse(
            "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>"
            +"<StackPanel><TextBlock Text='{Binding Title}' TextTrimming='CharacterEllipsis' FontSize='12' FontWeight='SemiBold'/>"
            +"<TextBlock Text='{Binding Caption}' Foreground='#8A92A1' FontSize='10' Margin='0,4,0,0'/></StackPanel></DataTemplate>");
    }

    internal void SetLanguage(string lang)
    {
        _language=I18n.Normalize(lang);
        I18n.Lang=_language;
        try { SaveSettings(); } catch { }
        ApplyLanguage();
        RefreshScreen();
    }

    void ApplyLanguage()
    {
        I18n.Lang=_language;
        Title=I18n.T("CYANHEM · Collaboration Studio","CYANHEM · 协作工作室")+(Defaults.Auto?I18n.T("  /  Personal","  /  自用版"):"");
        void Txt(string name,string en,string zh) => ((TextBlock)ControlNamed(name)).Text=I18n.T(en,zh);
        void Btn(string name,string en,string zh) => ((Button)ControlNamed(name)).Content=I18n.T(en,zh);
        void Chk(string name,string en,string zh) => ((CheckBox)ControlNamed(name)).Content=I18n.T(en,zh);

        Btn("NewButton","+   New Session","＋    新建协作");
        Txt("SessionsLabel","Sessions","会话记录");
        Txt("DemoText","Local Demo","本地演示");
        Txt("SettingsText","Settings","运行设置");
        Txt("LangText","中文 / EN","English / 中文");
        _langButton.ToolTip=I18n.T("Switch interface to 简体中文","将界面切换为 English");
        Txt("WorkspaceFooter","◉  Local Workspace","◉  本地工作区");

        _openButton.Content=I18n.T("Change Folder","更换目录");
        _exportButton.Content=I18n.T("Export","导出记录");
        Txt("ApprovalBannerText",
            "Plan & assignments await your review  ·  No files will be modified and no model calls will run until approved. Check the milestone tree on the right, then click Approve & Build or enter feedback to Request Changes.",
            "计划与分工待人工审阅  ·  未批准前不会修改项目文件，也不会发起模型调用。核对右侧里程碑树后，可点「批准并实施」，或输入修改意见点「退回修改」。");
        Txt("ComposerPlaceholder","Add follow-up notes or adjust next steps...","补充要求或调整下一步…");
        _pauseButton.Content=I18n.T("Pause","暂停");

        Btn("HistoryTools","Memory & Checkpoints","项目记忆与检查点");
        Txt("ProgressHeading","Progress","协作进度");
        Txt("CriteriaHeading","Acceptance Criteria","验收清单");
        Txt("PlanHeading","Plan","实施计划");
        Txt("ReviewHeading","Review Notes","审阅意见");
        Txt("ReportHeading","Activity","执行动态");

        Txt("TopBreadcrumb","Workspace    /    New Session","工作区    /    新建协作");
        Txt("HeroTitle","What would you like to build?","今天想完成什么？");
        Txt("HeroSubtitle",
            "Pick any A-guides-B pair (Codex / Antigravity / DeepSeek) for planning, execution, and cross-review.",
            "自由选择 A 指导 B（Codex / Antigravity / DeepSeek），协作规划、实施与交叉复审。");
        Txt("GoalPlaceholder","Describe your goal, constraints to preserve, and acceptance criteria...","写下目标、希望保留的内容和验收标准…");
        Btn("CreateButton","Create Session    ↗","创建会话    ↗");
        ((Button)ControlNamed("PickButton")).ToolTip=I18n.T("Select project folder","选择项目目录");
        if(string.IsNullOrEmpty(_project)) _pickedPath.Text=I18n.T("Select Project Folder","选择项目文件夹");

        Txt("ModelsLabel","Models","合作模型");
        Txt("PrimaryLabel","Guide (A)","指导方 (A)");
        Btn("SwapModelsButton","Guides  ⇄","指导  ⇄");
        ((Button)ControlNamed("SwapModelsButton")).ToolTip=I18n.T("Swap Guide (A) and Builder (B)","一键互换指导方与执行方");
        Txt("SecondaryLabel","Builder (B)","执行方 (B)");
        _primaryBox.ToolTip=I18n.T("Lead model for planning, review, and audit","负责规划、复审与终审的主导模型");
        _secondaryBox.ToolTip=I18n.T("Partner model for peer challenge and execution","负责评议与实施的协同模型");

        Txt("TestLabel","Verify","测试");
        Txt("TestPlaceholder","Optional · PowerShell command, e.g. npm.cmd test","可选 · PowerShell 命令，例如 npm.cmd test");
        Chk("DeepMode","Independent Audit","独立终审");
        ((CheckBox)ControlNamed("DeepMode")).ToolTip=I18n.T("Run a fresh read-only audit after all milestone reviews pass","逐项复审通过后，开启全新只读会话再次核对");
        Chk("Gate","Human Approval","人工审阅计划");
        Chk("Dynamic","Dynamic Split","动态分工");
        ((CheckBox)ControlNamed("Dynamic")).ToolTip=I18n.T("Allow A and B to alternate milestones with cross-review; uncheck for fixed A-guides-B","开启后 A 与 B 可按里程碑动态轮换实施并交叉复审；关闭则固定由 A 指导复审、B 负责实施");
        Chk("Remember","Project Memory","项目记忆");
        Txt("MinutesLabel","Run Limit","单次时限");
        Txt("MinutesUnit","min","分钟");
        ((TextBox)ControlNamed("Minutes")).ToolTip=I18n.T("1–1440 min; clock pauses while waiting for approval","1–1440 分钟，等待人工审阅期间不计时");

        ((Expander)ControlNamed("AdvancedExpander")).Header=I18n.T("Advanced Settings","高级协作设置");
        Chk("Points","Git Checkpoints","Git 检查点");
        ((CheckBox)ControlNamed("Points")).ToolTip=I18n.T("Snapshots tracked and untracked non-ignored files; restores to a separate folder","保存已跟踪文件和未忽略的新文件，恢复到独立目录");
        Txt("PointsWarning",
            "Note: Git checkpoints save tracked files and all untracked files not ignored by .gitignore. Ensure no unignored secrets or private files exist before enabling.",
            "提示：Git 检查点会保存已跟踪文件及所有未被 .gitignore 忽略的新文件，启用前请确认目录中不含未忽略的密钥或隐私文件。");
        Txt("PreferencesLabel","Preferences","分工偏好");
        ((TextBox)ControlNamed("Preferences")).ToolTip=I18n.T("Describe strengths or assignment preferences for A and B","可填写 A 与 B 各自擅长领域和协作偏好");
        Txt("LensesLabel","Special Review","专项复核");
        for(int i=0;i<LensKeys.Length;i++)
            ((CheckBox)ControlNamed("Lens"+i)).Content=I18n.LensName(LensKeys[i]);

        Txt("Step1Title","Plan","规划"); Txt("Step1Desc","Peer challenge & approval","交叉评议与人工审批");
        Txt("Step2Title","Build","实施"); Txt("Step2Desc","Milestone builds & tests","分阶段实施与测试");
        Txt("Step3Title","Review","复审"); Txt("Step3Desc","Evidence check & rework","逐项核实，按需返工");
        Txt("Step4Title","Audit","终审"); Txt("Step4Desc","Fresh-session final check","新会话复核整体成果");
    }

    void Hook()
    {
        _newButton.Click += (_,_) => { Select(null); _goalBox.Focus(); };
        _demoButton.Click += async (_,_) =>
        {
            Create(true);
            if(_selected?.Demo==true) await Start();
        };
        _langButton.Click += (_,_) => SetLanguage(I18n.IsZh ? I18n.English : I18n.Chinese);
        _timer.Tick+=(_,_) =>
        {
            _elapsed.Text=I18n.T("Elapsed  ","本次已运行  ")+FormatClock(_watch.Elapsed);
            if(_selected?.Active!=true || _cancel==null || _cancel.IsCancellationRequested)return;
            long now=DateTime.UtcNow.Ticks;
            if(now-_selected.LastCheckpoint<TimeSpan.FromSeconds(10).Ticks)return;
            _selected.LastCheckpoint=now;
            if(!Save(_selected)) _cancel?.Cancel();
        };
        _openButton.Click += (_,_) => ChooseDirectory();
        _exportButton.Click += (_,_) => Export();
        _runButton.Click += async (_,_) => await Start();
        _pauseButton.Click += (_,_) => Pause();
        _sendButton.Click += (_,_) => AddNote();
        _settingsButton.Click += (_,_) => Settings();
        Closing += (_,args) =>
        {
            if (_cancel != null)
            {
                args.Cancel = true;
                StopForExit();
            }
            else if (_starting)
            {
                args.Cancel = true;
                _closing = true;
            }
        };
    }

    static string Safe(Exception error) { return CommandLine.Redact(error.Message); }

    void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath) || new FileInfo(_settingsPath).Length > 8192) return;
            var values = new System.Web.Script.Serialization.JavaScriptSerializer()
                .Deserialize<Dictionary<string,object>>(File.ReadAllText(_settingsPath));
            int Read(string key,int fallback)
            {
                int parsed;
                return values.TryGetValue(key,out object value) && int.TryParse(Convert.ToString(value),out parsed) ? parsed : fallback;
            }
            _limit=Bound(Read("limit",12),1,24);
            _timeout=Bound(Read("timeout",45),5,240);
            _hours=Bound(Read("hours",8),1,24);
            _minutes=Bound(Read("minutes",_hours*60),1,1440);
            _callBudget=Bound(Read("callBudget",0),0,500);
            _approveDefault=!values.TryGetValue("gate",out object approve) || !(approve is bool enabled) || enabled;
            _approveToolsDefault=values.TryGetValue("approveTools",out object approveTools)
                && approveTools is bool allowed ? allowed : Defaults.Auto;
            _demoDefault=values.TryGetValue("demo",out object demo) && demo is bool useDemo && useDemo;
            string Text(string key,string fallback) =>
                values.TryGetValue(key,out object value) && value!=null ? Convert.ToString(value).Trim() : fallback;
            _language=I18n.Normalize(Text("lang",I18n.English));
            string p=Session.NormalizeProvider(Text("primary","Codex"));
            string s=Session.NormalizeProvider(Text("secondary","Antigravity"));
            _primaryDefault=p==""?"Codex":p;
            _secondaryDefault=s==""?Session.Other(_primaryDefault):s;
            _codexModel=Text("codexModel","");
            _agyModel=Text("agyModel","");
            _deepSeekModel=Text("deepSeekModel",DeepSeekConfig.DefaultModel);
            if(_deepSeekModel=="")_deepSeekModel=DeepSeekConfig.DefaultModel;
            string url=Text("deepSeekBaseUrl",DeepSeekConfig.DefaultBaseUrl);
            try { _deepSeekBaseUrl=DeepSeekApi.NormalizeBaseUrl(url); } catch { _deepSeekBaseUrl=DeepSeekConfig.DefaultBaseUrl; }
            _deepSeekKeyProtected=Text("deepSeekKeyProtected","");
        }
        catch (Exception) { }
    }

    void SaveSettings()
    {
        var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
        var content=serializer.Serialize(new {
            lang=_language,limit=_limit,timeout=_timeout,hours=_hours,minutes=_minutes,callBudget=_callBudget,
            gate=_approveDefault,approveTools=_approveToolsDefault,demo=_demoDefault,
            primary=_primaryDefault,secondary=_secondaryDefault,
            codexModel=_codexModel,agyModel=_agyModel,
            deepSeekModel=_deepSeekModel,deepSeekBaseUrl=_deepSeekBaseUrl,deepSeekKeyProtected=_deepSeekKeyProtected
        });
        string temp=_settingsPath+".tmp";
        File.WriteAllText(temp,content,new System.Text.UTF8Encoding(false));
        if (File.Exists(_settingsPath)) File.Replace(temp,_settingsPath,null);
        else File.Move(temp,_settingsPath);
    }

    void OnPairChanged(bool primaryChanged)
    {
        if(_syncingPair)return;
        string p=_primaryBox.SelectedItem as string ?? _primaryDefault;
        string s=_secondaryBox.SelectedItem as string ?? _secondaryDefault;
        _syncingPair=true;
        if(p==s)
        {
            if(primaryChanged) { s=_primaryDefault==p ? Session.Providers.First(item=>item!=p) : _primaryDefault; _secondaryBox.SelectedItem=s; }
            else { p=_secondaryDefault==s ? Session.Providers.First(item=>item!=s) : _secondaryDefault; _primaryBox.SelectedItem=p; }
        }
        _primaryDefault=p;
        _secondaryDefault=s;
        _syncingPair=false;
        try { SaveSettings(); } catch { }
        RefreshScreen();
    }

    void SwapPair()
    {
        _syncingPair=true;
        string oldPrimary=_primaryDefault;
        _primaryDefault=_secondaryDefault;
        _secondaryDefault=oldPrimary;
        _primaryBox.SelectedItem=_primaryDefault;
        _secondaryBox.SelectedItem=_secondaryDefault;
        _syncingPair=false;
        try { SaveSettings(); } catch { }
        RefreshScreen();
    }

    DeepSeekConfig BuildDeepSeekConfig(Session session) => new()
    {
        ApiKey=DeepSeekApi.ResolveKey(_deepSeekKeyProtected),
        BaseUrl=_deepSeekBaseUrl,
        Model=string.IsNullOrWhiteSpace(session?.DeepSeekModel)?_deepSeekModel:session.DeepSeekModel
    };

    void Populate()
    {
        _refreshing=true;
        _list.ItemsSource=_sessions.OrderByDescending(session=>session.Updated)
            .Select(session=>new SessionRow { Session=session }).ToList();
        _list.SelectedItem=_list.Items.Cast<SessionRow>().FirstOrDefault(row=>row.Session==_selected);
        _refreshing=false;
    }

    bool Save(Session session)
    {
        try { _archive.Save(session); return true; }
        catch (Exception error) { _state.Text=I18n.T("Save failed","存档失败"); ShowFailure(I18n.T("Unable to write session to disk. Check disk space and folder permissions.","当前记录无法写入磁盘。请检查用户目录的磁盘空间和权限。"),error); return false; }
    }

    void Select(Session session)
    {
        _selected=session;
        _historySize=60;
        _composer.Clear();
        RefreshScreen();
        _scroll.ScrollToEnd();
    }

    void ShowHistory()
    {
        int skip=Math.Max(0,(_selected?.Messages.Count??0)-_historySize);
        _olderButton.Visibility=skip>0?Visibility.Visible:Visibility.Collapsed;
        _olderButton.Content=I18n.T("Load earlier messages ("+skip+" more)","加载更早的记录（还剩 "+skip+" 条）");
        _messages.ItemsSource=_selected?.Messages.Skip(skip).ToList();
    }

    void RefreshScreen()
    {
        var session=_selected;
        bool welcome=session==null;
        ((FrameworkElement)_layoutWindow.FindName("Welcome")).Visibility=welcome?Visibility.Visible:Visibility.Collapsed;
        foreach(string name in new[]{"ChatPane","DetailPane"})
            ((FrameworkElement)_layoutWindow.FindName(name)).Visibility=welcome?Visibility.Collapsed:Visibility.Visible;
        bool needsDeepSeekKey=(_primaryDefault=="DeepSeek" || _secondaryDefault=="DeepSeek") && string.IsNullOrWhiteSpace(DeepSeekApi.ResolveKey(_deepSeekKeyProtected));
        string pair=_primaryDefault+I18n.T(" guides "," 指导 ")+_secondaryDefault;
        _newInfo.Text=_demoDefault?I18n.T("New sessions use Offline Demo; disable in Settings for real projects.","新会话使用离线演示，实际项目请在运行设置中关闭演示。"):
            needsDeepSeekKey
                ? pair+I18n.T("   ·   DeepSeek API Key not set — configure in Settings or DEEPSEEK_API_KEY","   ·   未配置 DeepSeek API Key，请先在左下角「运行设置」填写或配置环境变量 DEEPSEEK_API_KEY")
                : I18n.IsZh
                    ? pair+"   ·   每批最多 "+_limit+" 轮   ·   静默超时 "+_timeout+" 分钟"+(_callBudget>0?"   ·   调用预算 "+_callBudget+" 次":"")+"   ·   "+(_approveToolsDefault?"AGY 全权限":"沿用本机工具审批")
                    : pair+"   ·   Up to "+_limit+" rounds/batch   ·   Idle timeout "+_timeout+" min"+(_callBudget>0?"   ·   Budget "+_callBudget+" calls":"")+"   ·   "+(_approveToolsDefault?"AGY full auto-approve":"Default tool approval");
        _newInfo.Foreground=BrushOf(needsDeepSeekKey && !_demoDefault?"#F1AD71":"#91A5B4");
        _heading.Text=session?.Title() ?? I18n.T("Welcome","欢迎回来");
        _directory.Text=session?.Demo==true?I18n.T("Offline Demo · No workspace linked","离线示例 · 未关联项目"):session?.Directory ?? "";
        _directory.ToolTip=session?.Directory ?? "";
        _exportButton.IsEnabled=session!=null;
        ShowHistory();
        string planner=session?.Adaptive==true?session.Lead():"Codex";
        _plan.Text=session==null ? I18n.T("Once created, the lead planner will organize milestones and acceptance criteria.","创建会话后，规划方将先整理里程碑、分工和验收条件。")
            : session.Plan.Length==0 ? I18n.T("Waiting for "+planner+" to generate a plan.","等待 "+planner+" 生成实施计划。") : Session.Clip(session.Plan,1400);
        _review.Text=session==null || session.Advice.Length==0 ? I18n.T("Review evidence and rework feedback will appear here.","审阅完成后会显示证据和返工意见。") : Session.Clip(session.Advice,1250);
        _report.Text=session!=null && session.Active
            ? session.LiveLog.Length==0 ? I18n.T("Session started; waiting for output. Will auto-pause if idle timeout is reached.","已启动本地 CLI，等待输出。长时间没有输出时会按无输出超时设置自动暂停。") : Session.Clip(session.LiveLog,950)
            : session==null || session.Report.Length==0 ? I18n.T("Latest build summary will appear here.","展示最近一轮的执行摘要。") : Session.Clip(session.Report,950);
        _phase.Text=session==null ? "" : I18n.IsZh
            ? "第 "+session.Round+" 轮  ·  "+session.Phase()+"  ·  每批最多 "+session.Limit+" 轮"
            : "Round "+session.Round+"  ·  "+session.Phase()+"  ·  Batch max "+session.Limit;
        _round.Text=session==null?"":I18n.IsZh
            ? "单次 "+session.ClockLimit()+"  ·  静默超时 "+session.Timeout+" 分钟"
                +"\n调用 "+session.Calls+(session.CallBudget>0?" / "+session.CallBudget:"")+" 次"
                +(session.Reworks>0?"  ·  返工 "+session.Reworks+" 次":"")
                +(session.ElapsedSeconds>0?"  ·  累计 "+FormatClock(TimeSpan.FromSeconds(session.ElapsedSeconds)):"")
            : "Run limit "+session.ClockLimit()+"  ·  Idle "+session.Timeout+" min"
                +"\nCalls "+session.Calls+(session.CallBudget>0?" / "+session.CallBudget:"")
                +(session.Reworks>0?"  ·  Reworks "+session.Reworks:"")
                +(session.ElapsedSeconds>0?"  ·  Total "+FormatClock(TimeSpan.FromSeconds(session.ElapsedSeconds)):"");
        var criteria=(StackPanel)_layoutWindow.FindName("Criteria");
        criteria.Children.Clear();
        ((TextBlock)_layoutWindow.FindName("Score")).Text=session?.Progress()??"";
        ((ProgressBar)_layoutWindow.FindName("Meter")).Value=session?.Cards.Count>0
            ? 100.0*session.Cards.Count(card=>card.Passed)/session.Cards.Count : 0;
        if(session!=null)
        {
            int group=0;
            foreach(var item in session.Cards)
            {
                if(session.Adaptive && group!=item.Group)
                {
                    group=item.Group;
                    criteria.Children.Add(new TextBlock{Text="M"+group+"   /   "+item.ResolvedOwner(), ToolTip=item.Why, Foreground=BrushOf("#84D9D6"), FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,8,0,2)});
                    if(!string.IsNullOrWhiteSpace(item.Why))
                        criteria.Children.Add(new TextBlock{Text=item.Why, Foreground=BrushOf("#8FA2B1"), FontSize=11, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,0,0,4)});
                }
                criteria.Children.Add(new TextBlock {
                    Text=(item.Passed?"✓  ":item.Evidence.Length>0?"×  ":"○  ")+item.Code+"   "+item.Title,
                    ToolTip=item.Evidence.Length>0 ? item.Evidence : I18n.T("Pending verification","等待核验"),
                    Foreground=BrushOf(item.Passed?"#82DFCD":item.Evidence.Length>0?"#F8BB85":"#AFBEC9"),
                    TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,3,0,5)
                });
            }
            if(!string.IsNullOrEmpty(session.Command))
                criteria.Children.Add(new TextBlock { Text=I18n.T("Local verify  ·  ","本地验证  ·  ")+session.Command,
                    TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=BrushOf("#AABCCE"),ToolTip=session.LastCheck });
        }
        _mode.Text=session?.Demo==true?I18n.T("Offline Demo  ·  Simulated workflow, no model calls or file changes","离线演示  ·  使用预设示例，无模型调用及项目改动"):
            I18n.T("Codex read-only   ·   ","Codex 只读   ·   ")+(session?.ApproveTools==true?I18n.T("Antigravity full auto-approve","Antigravity 全部工具自动批准"):I18n.T("Antigravity restricted tools","Antigravity 受限工具模式"));
        if(session?.Adaptive==true)
        {
            string pairText=session.DisplayActor(session.Lead())+I18n.T(" guides "," 指导 ")+session.DisplayActor(session.Partner());
            string permText=session.Demo?I18n.T("No model calls","无模型调用"):session.Participants().Contains("Antigravity")?(session.ApproveTools?I18n.T("AGY full auto-approve","AGY 实施时全权限"):I18n.T("Restricted tools","受限工具")):I18n.T("Workspace-sandboxed tools","工作区受限工具");
            _mode.Text=(session.Demo?I18n.T("Offline Demo  ·  ","离线演示  ·  "):"")+pairText+"  ·  "+(session.Dynamic?I18n.T("Dynamic split","动态分工"):I18n.T("Fixed roles","固定实施"))+"  ·  "+permText;
            int groups=session.Cards.Count==0?0:session.Cards.Max(card=>card.Group);
            string progressLine=groups==0?I18n.T("Awaiting plan","等待计划"):
                session.Next==Stage.Approval?I18n.T("Awaiting approval  ·  "+groups+" milestones","待人工审阅  ·  共 "+groups+" 个里程碑"):
                session.Next==Stage.Done?I18n.T("Completed all "+groups+" milestones","已完成全部 "+groups+" 个里程碑"):
                session.Actor()+"  ·  "+(session.Global()?I18n.T("Global review","全局复核"):"M"+session.Current+" / "+groups);
            _phase.Text+="\n"+progressLine;
            if(session.Focus.Count>0)_round.Text+="\n"+I18n.T("Lenses  ·  ","专项  ·  ")+string.Join(" / ",session.Focus.Select(I18n.LensName));
        }
        _mode.Text=(session?.Deep==true?I18n.T("Deep · Independent Audit","深度 · 独立终审"):I18n.T("Itemized Review","逐项复审"))+"   /   "+_mode.Text;
        bool running=session!=null && session.Active;
        bool busy=_cancel!=null || _starting;
        _elapsed.Visibility=running?Visibility.Visible:Visibility.Collapsed;
        _demoButton.IsEnabled=!busy;
        _langButton.IsEnabled=!busy;
        bool awaiting=session?.Next==Stage.Approval;
        ((FrameworkElement)ControlNamed("ApprovalBanner")).Visibility=awaiting?Visibility.Visible:Visibility.Collapsed;
        ((Button)ControlNamed("HistoryTools")).Visibility=session?.Adaptive==true?Visibility.Visible:Visibility.Collapsed;
        ((Button)ControlNamed("HistoryTools")).IsEnabled=!busy;
        _sendButton.Content=awaiting?I18n.T("Request Changes","退回修改"):I18n.T("Send Note","发送补充");
        _runButton.Content=awaiting?I18n.T("Approve & Build  →","批准并实施  →"):session?.Messages.Count<=2 && session?.Next==Stage.Plan ? I18n.T("Start  →","开始协作  →") :
            session?.Next==Stage.Done ? I18n.T("Done","已完成") : I18n.T("Resume  →","继续协作  →");
        _runButton.IsEnabled=session!=null && !busy && session.Next!=Stage.Done;
        _settingsButton.IsEnabled=!busy;
        _newButton.IsEnabled=!busy;
        _list.IsEnabled=!busy;
        _openButton.Visibility=session?.Demo==true?Visibility.Collapsed:Visibility.Visible;
        _openButton.IsEnabled=!busy && session?.Demo!=true;
        _composer.IsEnabled=session!=null && !_starting;
        _sendButton.IsEnabled=session!=null && !_starting;
        _pauseButton.Visibility=running ? Visibility.Visible : Visibility.Collapsed;
        _runButton.Visibility=running ? Visibility.Collapsed : Visibility.Visible;
        _state.Text=running ? I18n.T("Running · ","自动执行 · ")+session.Phase() : _starting ? I18n.T("Checking local setup","正在检查本机环境") :
            string.IsNullOrWhiteSpace(session?.Reason) ? I18n.T("Ready","准备就绪") : session.Reason;
        _dot.Fill=BrushOf(running ? "#58D6A1" : awaiting ? "#78E7E0" : session?.Next==Stage.Done ? "#65D7B0" : "#7E88A0");
        if (running) _hint.Text=I18n.T("Running — you can add notes anytime; click Pause to stop immediately and save state.","协作运行中，可输入补充要求；点「暂停」会立即停止 CLI 进程并保存进度。");
        else if (session!=null) _hint.Text=session.Next==Stage.Done
            ? I18n.T("All acceptance checks passed. Export the transcript or add notes to restart.","已完成全部验收。可以导出记录，也可补充要求重新启动。")
            : I18n.T("Sending a note will trigger replanning with your updated requirements.","补充会启动新一轮规划，然后按新的要求继续协作。");
        else _hint.Text=I18n.T("Add follow-up notes or adjust direction at any time.","补充下一步要求，可随时中途打断和调整。");
        if(awaiting)_hint.Text=I18n.T("Review the plan and assignments. Enter feedback to request changes, or approve directly.","核对计划与分工。填写意见并退回，或直接批准。");
        if (running) _scroll.ScrollToEnd();
        Populate();
    }

    void RefreshCurrent() { Dispatcher.BeginInvoke(new Action(RefreshScreen),DispatcherPriority.Background); }

    bool PickProject()
    {
        using var choose=new Forms.FolderBrowserDialog
        {
            Description=I18n.T("Select the local project folder for collaboration","选择协作需要读取和修改的本地项目文件夹"),
            ShowNewFolderButton=true,SelectedPath=_project??""
        };
        if (choose.ShowDialog()!=Forms.DialogResult.OK) return false;
        _project=Path.GetFullPath(choose.SelectedPath);
        _pickedPath.Text=_project;
        _pickedPath.ToolTip=_project;
        return true;
    }

    internal object ControlNamed(string name) => _layoutWindow.FindName(name);
    internal Session SelectedSession => _selected;
    internal void SelectSession(Session session) => Select(session);

    void Create(bool demo=false)
    {
        demo=demo || _demoDefault;
        if(!demo && string.IsNullOrWhiteSpace(_goalBox.Text))
        {
            _newInfo.Text=I18n.T("Please enter your goal and expected outcome first.","请先输入任务目标和希望看到的结果。");
            _goalBox.Focus();
            return;
        }
        if(!demo && !Directory.Exists(_project) && !PickProject())return;
        bool Enabled(string name)=>((CheckBox)ControlNamed(name)).IsChecked==true;
        int minutes=480;
        if(!demo && (!int.TryParse(((TextBox)ControlNamed("Minutes")).Text,out minutes) || minutes<1 || minutes>1440))
        {
            _newInfo.Text=I18n.T("Run limit must be between 1 and 1440 minutes.","单次时限请填写 1 至 1440 分钟。");
            return;
        }
        var session=new Session
        {
            Directory=demo?Home:_project,
            Goal=demo?I18n.T("Demo · Add status filters to task list","演示 · 为任务列表增加状态筛选"):_goalBox.Text.Trim(),
            Limit=demo?6:_limit,Timeout=_timeout,Hours=_hours,ApprovePlan=demo || Enabled("Gate"),
            Minutes=demo?30:minutes, CallBudget=demo?0:_callBudget,
            Adaptive=true, Dynamic=demo || Enabled("Dynamic"),
            Primary=_primaryDefault, Secondary=_secondaryDefault, PeerLead=_primaryDefault=="Antigravity",
            CodexModel=_codexModel, AgyModel=_agyModel, DeepSeekModel=_deepSeekModel,
            Memory=!demo && Enabled("Remember"),Snapshots=!demo && Enabled("Points"),
            Preferences=demo?"":((TextBox)ControlNamed("Preferences")).Text.Trim(),
            Focus=demo?new List<string>{"UI"}:Enumerable.Range(0,LensKeys.Length).Where(index=>Enabled("Lens"+index))
                .Select(index=>LensKeys[index]).ToList(),
            ApproveTools=!demo && _approveToolsDefault,Demo=demo,Structured=true,
            Deep=demo || ((CheckBox)_layoutWindow.FindName("DeepMode")).IsChecked==true,
            Command=demo?"":((TextBox)_layoutWindow.FindName("TestCommand")).Text.Trim()
        };
        session.Add(I18n.RoleYou,I18n.T("Goal","任务目标"),session.Goal);
        if (session.Demo) session.Add(I18n.RoleSystem,I18n.T("Demo Mode","演示模式"),
            I18n.T("Offline simulation — no model calls, no network, and no workspace edits. Demonstrates ("+session.PairLabel()+"): planning, peer challenge, human approval, role-switching builds, UI lens rework, and independent audit.",
                "不启动模型、不访问网络、不修改项目文件。按当前所选组合（"+session.PairLabel()+"）演示规划评议、人工审阅、换人实施、交叉复审、专项界面否决返工与独立终审。"));
        if (!Save(session)) return;
        _sessions.Add(session);
        if(!demo)
        {
            _goalBox.Clear();
            ((TextBox)_layoutWindow.FindName("TestCommand")).Clear();
        }
        Select(session);
    }

    void ChooseDirectory()
    {
        if (_selected==null || _selected.Active || _selected.Demo) return;
        using var choose=new Forms.FolderBrowserDialog
        {
            Description=I18n.T("Select the project folder for this session","选择这个会话所使用的项目文件夹"),
            ShowNewFolderButton=false,SelectedPath=_selected.Directory
        };
        if (choose.ShowDialog()!=Forms.DialogResult.OK) return;
        if(!_selected.SwitchDirectory(choose.SelectedPath)) return;
        Save(_selected);
        RefreshScreen();
    }

    void AddNote()
    {
        if (_selected==null) return;
        string note=_composer.Text.Trim();
        if (note.Length==0)
        {
            if(_selected.Next==Stage.Approval)
            {
                _hint.Text=I18n.T("Enter revision feedback first, then click Request Changes.","请先输入修改意见，再点击「退回修改」。");
                _composer.Focus();
            }
            return;
        }
        try
        {
            _selected.Note(note);
            _composer.Clear();
            if(!Save(_selected)) _cancel?.Cancel();
            RefreshScreen();
        }
        catch (Exception error) { ShowFailure(I18n.T("Unable to add note.","无法加入补充要求。"),error); }
    }

    async Task Start()
    {
        if(_starting || _cancel!=null || _selected==null || _selected.Active || _selected.Next==Stage.Done)return;
        if(!string.IsNullOrWhiteSpace(_composer.Text))
        {
            bool revise=_selected.Next==Stage.Approval;
            AddNote();
            if(revise)return;
            if(!string.IsNullOrWhiteSpace(_composer.Text))return;
        }
        _starting=true;
        RefreshScreen();
        try { await StartCore(); }
        finally
        {
            _starting=false;
            if(_closing && _cancel==null)
            {
                _closing=false;
                Close();
            }
            else RefreshScreen();
        }
    }

    async Task StartCore()
    {
        if (_selected==null || _selected.Active || _selected.Next==Stage.Done) return;
        Session session=_selected;
        if (!session.Demo && !Directory.Exists(session.Directory))
        {
            ShowFailure(I18n.T("Project folder was moved or deleted. Choose the current folder to continue.","项目文件夹已移走。请选择当前项目目录后继续。"),new DirectoryNotFoundException());
            return;
        }
        var activeProviders=session.Adaptive ? session.Participants() : new[]{"Codex","Antigravity"};
        bool usesCodex=activeProviders.Contains("Codex");
        bool usesAgy=activeProviders.Contains("Antigravity");
        bool usesDeepSeek=activeProviders.Contains("DeepSeek");
        if (!session.Demo)
        {
            if (usesDeepSeek)
            {
                var dsCfg=BuildDeepSeekConfig(session);
                if (string.IsNullOrWhiteSpace(dsCfg.ApiKey))
                {
                    MessageBox.Show(I18n.T(
                        "This session uses DeepSeek, but no API Key is configured.\n\nOpen Settings to enter your DeepSeek API Key (DPAPI-encrypted locally), or set the DEEPSEEK_API_KEY environment variable.",
                        "当前协作包含 DeepSeek，尚未配置 API Key。\n\n请点击左下角「运行设置」填写 DeepSeek API Key，或配置环境变量 DEEPSEEK_API_KEY 后再点「继续协作」。"),
                        I18n.T("CYANHEM DeepSeek Check","CYANHEM DeepSeek 检查"),MessageBoxButton.OK,MessageBoxImage.Information);
                    return;
                }
                try { DeepSeekApi.NormalizeBaseUrl(dsCfg.BaseUrl); }
                catch (Exception error) { ShowFailure(I18n.T("Invalid DeepSeek Base URL. Check Settings.","DeepSeek 接口地址无效，请在运行设置中检查。"),error); return; }
            }
            if (usesCodex || usesAgy)
            {
                try
                {
                    string agy=usesAgy?await Task.Run(()=>CommandLine.Login("agy")):"";
                    string codex=usesCodex?await Task.Run(()=>CommandLine.Login("codex")):"";
                    if(_closing)return;
                    if ((usesAgy && !CommandLine.IsSignedIn(agy)) || (usesCodex && !CommandLine.IsSignedIn(codex)))
                    {
                        var lines=new List<string>();
                        if(usesAgy)lines.Add("Antigravity: "+agy);
                        if(usesCodex)lines.Add("Codex: "+codex);
                        MessageBox.Show(I18n.T(
                            "Required local CLIs must be signed in first.\n\n"+string.Join("\n",lines)+"\n\nSign in and click Resume.",
                            "本次协作所需的本机 CLI 需要先完成登录。\n\n"+string.Join("\n",lines)+"\n\n完成登录后，再点「继续协作」。"),
                            I18n.T("CYANHEM Login Check","CYANHEM 登录检查"),
                            MessageBoxButton.OK,MessageBoxImage.Information);
                        return;
                    }
                }
                catch (Exception error) { if(!_closing)ShowFailure(I18n.T("Could not verify local CLI login status.","无法检查本机 CLI 的登录状态。"),error); return; }
            }
        }
        string dsModelActive=string.IsNullOrWhiteSpace(session.DeepSeekModel)?_deepSeekModel:session.DeepSeekModel;
        string consent=session.Demo ? "" : I18n.IsZh
            ? "工作目录：\n"+session.Directory+"\n\n"+
                "协作组合："+session.DisplayActor(session.Lead())+" 指导 "+session.DisplayActor(session.Partner())+(session.Dynamic?"（动态分工）":"（固定分工）")+"\n\n"+
                "系统会将任务、计划和实际需要的项目上下文发送至所选 AI 服务。审阅阶段始终使用只读权限。\n\n"+
                (usesDeepSeek?"DeepSeek 通过 HTTPS API（"+_deepSeekBaseUrl+"，模型 "+dsModelActive+"）调用，工具操作严格限制在当前工作目录内。\n":"")+
                (usesCodex && (session.Dynamic || session.Partner()=="Codex")?"Codex 实施阶段使用 workspace-write 沙盒写入当前工作区。\n":"")+
                (session.Memory?"规划时会引用此目录的相关历史摘要。\n":"")+
                (session.Snapshots?"Git 检查点会将已跟踪文件及所有未被 .gitignore 忽略的新文件写入本地 Git 对象库，启用前请确认目录中不含未忽略的密钥或隐私文件。恢复时仅输出到独立目录，不覆盖原文件。\n":"")+
                (session.Next==Stage.Approval?"确认后批准当前方案并开始实施。\n":"")+
                (usesAgy
                    ? (session.ApproveTools
                        ? "Antigravity 将跳过全部工具权限提示，可在当前 Windows 账户权限下执行命令和使用工具。它没有仅限于所选项目目录的操作隔离。请只对你信任的任务启用。\n\n"
                        : "Antigravity 使用本机 accept-edits 权限设置。如果需要未经授权的终端命令，将暂停并保存现场。\n\n")
                    : "\n")+
                (string.IsNullOrEmpty(session.Command)?"":"每次实施后会在此目录以当前用户权限运行 Windows PowerShell 命令，独立于工具审批。请核对命令和项目脚本。\n"+session.Command+"\n\n")+
                "模型调用遵循各账号或 API 提供商计费。每批最多 "+session.Limit+" 轮，单次最长 "+session.ClockLimit()+(session.CallBudget>0?"，总调用预算 "+session.CallBudget+" 次":"")+"。你可随时暂停。开始后不再逐轮询问。\n\n现在开始？"
            : "Workspace:\n"+session.Directory+"\n\n"+
                "Models: "+session.DisplayActor(session.Lead())+" guides "+session.DisplayActor(session.Partner())+(session.Dynamic?" (Dynamic split)":" (Fixed roles)")+"\n\n"+
                "Tasks, plans, and required project context will be sent to the selected AI providers. Review stages always run read-only.\n\n"+
                (usesDeepSeek?"DeepSeek calls "+_deepSeekBaseUrl+" (model "+dsModelActive+") via HTTPS with tools strictly confined to the workspace directory.\n":"")+
                (usesCodex && (session.Dynamic || session.Partner()=="Codex")?"Codex executes builds inside the workspace-write sandbox.\n":"")+
                (session.Memory?"Planning will recall relevant completed summaries from this folder.\n":"")+
                (session.Snapshots?"Git checkpoints capture tracked files and all untracked files NOT ignored by .gitignore. Ensure no unignored secrets exist. Restores extract to a separate folder without overwriting.\n":"")+
                (session.Next==Stage.Approval?"Confirming approves the current plan and begins implementation.\n":"")+
                (usesAgy
                    ? (session.ApproveTools
                        ? "Antigravity will skip all tool permission prompts under your current Windows user permissions (not confined strictly to this folder). Enable only for trusted tasks.\n\n"
                        : "Antigravity uses accept-edits mode. Unapproved shell commands will pause safely and preserve state.\n\n")
                    : "\n")+
                (string.IsNullOrEmpty(session.Command)?"":"After each build, CYANHEM runs this Windows PowerShell command under your current user (independent of CLI tool approval):\n"+session.Command+"\n\n")+
                "Usage follows your local CLI/API billing. Up to "+session.Limit+" rounds/batch, max "+session.ClockLimit()+" per run"+(session.CallBudget>0?", call budget "+session.CallBudget:"")+". You can pause anytime.\n\nStart now?";
        if (!session.Demo && MessageBox.Show(this,consent,I18n.T("Start Collaboration","开始自动协作"),MessageBoxButton.YesNo,
            MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
        if(!Save(session))return;
        try
        {
            if(session.Next==Stage.Approval)session.ConfirmPlan();
            session.BeginBatch();
        }
        catch(Exception error)
        {
            ShowFailure(I18n.T("Unable to start session.","无法开始协作。"),error);
            RefreshScreen();
            return;
        }
        session.Reason=I18n.T("Starting","正在开始");
        if(!Save(session))
        {
            session.Active=false;
            RefreshScreen();
            return;
        }
        _cancel=new CancellationTokenSource();
        _starting=false;
        RefreshScreen();
        session.Add(I18n.RoleSystem,I18n.T("Auto Loop","自动循环"),session.Adaptive
            ? session.Actor()+" · "+session.Phase()+I18n.T("  /  Run limit ","  /  本次上限 ")+session.ClockLimit()
            : "Codex Plan → Antigravity Build"+(session.Command==""?"":" → Verify")+" → Review"+(session.Deep?" → Audit":""));
        Save(session);
        _watch.Restart();
        _elapsed.Text=I18n.T("Elapsed  00:00:00","本次已运行  00:00:00");
        _timer.Start();
        int reviewFormatRetries=0;
        try
        {
            while (session.Active && session.Next!=Stage.Done && session.Round<=session.LastRound() && !_closing)
            {
                _cancel.Token.ThrowIfCancellationRequested();
                TimeSpan remaining=session.Budget()-_watch.Elapsed;
                if (remaining<=TimeSpan.Zero) throw new TimeoutException(I18n.T("Single-run duration limit reached.","自动协作达到单次运行上限。"));
                Stage step=session.Next;
                int revision=session.Revision;
                if(step==Stage.Verify)
                {
                    if(session.Demo)throw new InvalidOperationException(I18n.T("Demo mode cannot execute local commands.","演示不允许执行本地命令。"));
                    session.Log(I18n.T("Local verify · ","本地验证 · ")+session.Command);
                    if(!Save(session))throw new IOException(I18n.T("Failed to save verification progress.","无法保存验证进度。"));
                    RefreshScreen();
                    var result=await CommandLine.Test(session.Directory,session.Command,remaining,_cancel.Token,TimeSpan.FromMinutes(session.Timeout));
                    _cancel.Token.ThrowIfCancellationRequested();
                    session.Verify(result.Item1,result.Item2,revision);
                    if(!Save(session))break;
                    RefreshScreen();
                    continue;
                }
                if(step==Stage.Work && session.Adaptive && session.ApprovePlan && session.ApprovedRevision!=revision)
                {
                    if(session.PlannedRevision==revision && session.Cards.Count>0)
                    {
                        session.Next=Stage.Approval;
                        session.Pause(I18n.T("Waiting for your review of the plan and assignments.","等待你审阅计划和分工。"));
                        break;
                    }
                    session.Replan();
                    continue;
                }
                if(session.BudgetExceeded())
                {
                    session.Pause(I18n.T(
                        "Total call budget reached ("+session.Calls+" / "+session.CallBudget+"). Raise the call budget in Settings to continue.",
                        "已达到本会话总调用预算（"+session.Calls+" / "+session.CallBudget+" 次）。如需继续，可在运行设置中调高预算。"));
                    break;
                }
                session.Reason=I18n.T("Waiting for ","正在等待 ")+session.Actor()+" · "+session.Phase();
                if(session.Adaptive && session.Snapshots && step==Stage.Work && session.Baseline=="")
                {
                    await Capture(session,I18n.T("Pre-build","实施前"),_cancel.Token);
                    if(!session.Active)break;
                    remaining=session.Budget()-_watch.Elapsed;
                    if(remaining<=TimeSpan.Zero)throw new TimeoutException(I18n.T("Single-run duration limit reached.","已达到本次时限。"));
                    if(revision!=session.Revision){session.Replan();continue;}
                }
                string prompt=session.Prompt();
                if(step==Stage.Plan && session.Memory)prompt+=Recall(session);
                string actor=session.Actor();
                session.RecordCall(actor);
                session.Log(actor+I18n.T(" started "," 开始")+session.Phase());
                if(!Save(session))throw new IOException(I18n.T("Failed to persist progress; stopping.","无法保存实时进度，已停止后续阶段。"));
                RefreshScreen();
                string response=session.Demo
                    ? await CommandLine.Preview(session,step,_cancel.Token)
                    : actor=="DeepSeek"
                        ? await DeepSeekApi.Invoke(step,session.Directory,prompt,BuildDeepSeekConfig(session),session.Timeout,remaining,
                            line=>Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if(!session.Active || _cancel==null || _cancel.IsCancellationRequested)return;
                                session.Log(line);
                                _report.Text=string.Join("\n",session.LiveLog.Split('\n').Reverse().Take(7).Reverse());
                            })),_cancel.Token)
                        : await CommandLine.Invoke(step,session.Directory,prompt,session.Timeout,remaining,session.ApproveTools,
                            line=>Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if(!session.Active || _cancel==null || _cancel.IsCancellationRequested)return;
                                session.Log(line);
                                _report.Text=string.Join("\n",session.LiveLog.Split('\n').Reverse().Take(7).Reverse());
                            })),_cancel.Token,actor,null,session.ModelOf(actor));
                _cancel.Token.ThrowIfCancellationRequested();
                int milestone=session.Current;
                try { session.Accept(response,revision); }
                catch (FormatException error)
                {
                    if(step==Stage.Work)throw;
                    session.FormatWarning=error.Message;
                    reviewFormatRetries++;
                    if (reviewFormatRetries>=2)
                    {
                        session.Interrupt(I18n.T("Model failed protocol format twice consecutively. Inspect logs before retrying.","模型连续两次未提供符合格式的回复。可查看记录后重试。"));
                        break;
                    }
                    session.Add(I18n.RoleSystem,I18n.T("Format Retry","格式重试"),error.Message+I18n.T(" Retrying once automatically."," 将自动重试一次。"));
                    if(!Save(session))break;
                    RefreshScreen();
                    continue;
                }
                if(session.Snapshots && step==Stage.Review && revision==session.Revision && session.Next!=Stage.Work && session.Next!=Stage.Plan && session.Next!=Stage.Verify && session.Cards.Where(card=>card.Group==milestone).All(card=>card.Passed) && response.StartsWith("PASS"))
                    await Capture(session,"M"+milestone,_cancel.Token);
                else if(session.Snapshots && step==Stage.Review && session.Current>milestone)
                    await Capture(session,"M"+milestone,_cancel.Token);
                reviewFormatRetries=0;
                if(!Save(session))break;
                RefreshCurrent();
            }
        }
        catch (OperationCanceledException) { session.Interrupt(_closing?I18n.T("Paused before exit.","已在退出前暂停。"):I18n.T("Paused.","已暂停。")); }
        catch (Exception error)
        {
            string pauseNote=CommandLine.IsQuotaError(error.Message)
                ? I18n.T("Quota, balance, or rate limit reached; paused safely. Resume once quota recovers.","模型额度或速率已达上限，已安全暂停。等待额度恢复后点「继续协作」可从当前检查点续跑。")
                : error is TimeoutException ? Safe(error) : I18n.T("Encountered an issue; inspect logs before resuming.","本轮遇到问题，等待检查后继续。");
            session.Interrupt(pauseNote);
            session.Add(I18n.RoleSystem,I18n.T("Runtime Error","运行错误"),Safe(error));
            ShowFailure(I18n.T("Collaboration paused safely; workspace files and session history are preserved.","自动协作已安全暂停，项目文件和会话记录均予以保留。"),error);
        }
        finally
        {
            _timer.Stop();
            _watch.Stop();
            session.ElapsedSeconds+=(int)Math.Round(_watch.Elapsed.TotalSeconds);
            session.Active=false;
            Save(session);
            _cancel.Dispose();
            _cancel=null;
            RefreshScreen();
            _scroll.ScrollToEnd();
        }
    }

    void Pause()
    {
        Session session=_selected;
        if (session==null || _cancel==null) return;
        _state.Text=I18n.T("Pausing...","正在暂停…");
        _cancel.Cancel();
    }

    void StopForExit()
    {
        _closing=true;
        _cancel?.Cancel();
    }

    void Settings()
    {
        Session target=_selected?.Demo==true?null:_selected;
        bool hasSavedKey=!string.IsNullOrWhiteSpace(DeepSeekApi.UnprotectKey(_deepSeekKeyProtected));
        bool hasEnvKey=!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY"));
        var editor=new SettingsWindow(target?.Limit??_limit,target?.Timeout??_timeout,target?.Hours??_hours,target?.ApprovePlan??_approveDefault,
            target?.ApproveTools??_approveToolsDefault,_demoDefault,target?.Minutes??_minutes,target?.CallBudget??_callBudget,target?.Next==Stage.Approval,
            target?.CodexModel??_codexModel,target?.AgyModel??_agyModel,target?.DeepSeekModel??_deepSeekModel,_deepSeekBaseUrl,hasSavedKey,hasEnvKey,_deepSeekKeyProtected,_language) { Owner=this };
        if (editor.ShowDialog()!=true) return;
        _language=editor.SelectedLanguage;
        I18n.Lang=_language;
        _limit=editor.Limit; _timeout=editor.Timeout; _hours=editor.Hours; _minutes=editor.Minutes; _callBudget=editor.CallBudget;
        _approveDefault=editor.Approve; _approveToolsDefault=editor.ApproveTools; _demoDefault=editor.Demo;
        _codexModel=editor.CodexModel; _agyModel=editor.AgyModel;
        _deepSeekModel=editor.DeepSeekModel; _deepSeekBaseUrl=editor.DeepSeekBaseUrl;
        if(editor.ClearDeepSeekKey) _deepSeekKeyProtected="";
        else if(!string.IsNullOrWhiteSpace(editor.NewDeepSeekKey)) _deepSeekKeyProtected=DeepSeekApi.ProtectKey(editor.NewDeepSeekKey);
        ((CheckBox)ControlNamed("Gate")).IsChecked=_approveDefault;
        ((TextBox)ControlNamed("Minutes")).Text=editor.Minutes.ToString();
        if (target!=null)
        {
            target.Minutes=editor.Minutes; target.Limit=_limit; target.Timeout=_timeout; target.Hours=_hours; target.CallBudget=_callBudget;
            target.CodexModel=_codexModel; target.AgyModel=_agyModel; target.DeepSeekModel=_deepSeekModel;
            target.ApplyApprovalSetting(editor.Approve);
            target.ApproveTools=editor.ApproveTools;
            Save(target);
        }
        try { SaveSettings(); } catch (Exception error) { ShowFailure(I18n.T("Could not save settings locally.","设置未能保存到本机。"),error); }
        ApplyLanguage();
        RefreshScreen();
    }

    void Export()
    {
        if (_selected==null) return;
        var dialog=new SaveFileDialog
        {
            Title=I18n.T("Export Collaboration Transcript","导出协作记录"),
            FileName=I18n.T("collaboration-log.md","协作记录.md"),
            Filter=I18n.T("Markdown (*.md)|*.md|Text (*.txt)|*.txt","Markdown 文件 (*.md)|*.md|文本文件 (*.txt)|*.txt"),
            AddExtension=true,DefaultExt=".md"
        };
        if (dialog.ShowDialog(this)!=true) return;
        try { File.WriteAllText(dialog.FileName,Archive.Markdown(_selected),new System.Text.UTF8Encoding(false)); }
        catch (Exception error) { ShowFailure(I18n.T("Unable to export transcript.","无法导出协作记录。"),error); }
    }

    static void ShowFailure(string message,Exception error)
    {
        string detail=error.ToString();
        if(System.Text.RegularExpressions.Regex.IsMatch(detail,@"(?i)command.{0,80}permission|permission.{0,80}auto-denied|auto-denied.{0,80}permission"))
            message=I18n.T("Antigravity CLI denied a shell command under local permission settings. CYANHEM did not auto-approve it. Check CLI permissions and resume from the saved checkpoint.\n\n",
                "Antigravity 的本机权限设置拦截了终端命令。为保护项目，程序没有代为批准工具操作。请先检查本机 CLI 权限设置，再从已保存的检查点继续。\n\n");
        else if(CommandLine.IsQuotaError(detail))
            message=I18n.T("API/CLI quota, balance, or rate limit reached. Paused safely with workspace preserved. Resume once quota recovers or switch accounts/models.\n\n",
                "模型服务额度或速率已达上限，协作已安全暂停并保留现场。请等待额度恢复、更换模型或检查本机 CLI 账号后，点击「继续协作」从当前检查点恢复。\n\n");
        MessageBox.Show(message+"\n\n"+Safe(error),"CYANHEM",MessageBoxButton.OK,MessageBoxImage.Warning);
    }
}

public sealed class SettingsWindow : Window
{
    readonly TextBox _limitBox,_timeoutBox,_hoursBox,_budgetBox,_codexModelBox,_agyModelBox,_dsModelBox,_dsUrlBox;
    readonly PasswordBox _dsKeyBox;
    readonly CheckBox _approve,_approveTools,_demo;
    readonly ComboBox _langBox;
    bool _clearKey;
    int Read(TextBox box,int minimum,int maximum,int fallback)
    {
        int value;
        return int.TryParse(box.Text,out value)?Math.Max(minimum,Math.Min(maximum,value)):fallback;
    }
    public int Limit { get { return Read(_limitBox,1,24,12); } }
    public int Timeout { get { return Read(_timeoutBox,5,240,45); } }
    public int Minutes => Read(_hoursBox,1,1440,480);
    public int Hours => (Minutes+59)/60;
    public int CallBudget => Read(_budgetBox,0,500,0);
    public bool Approve { get { return _approve.IsChecked==true; } }
    public bool ApproveTools { get { return _approveTools.IsChecked==true; } }
    public bool Demo { get { return _demo.IsChecked==true; } }
    public string SelectedLanguage => _langBox.SelectedIndex==1 ? I18n.Chinese : I18n.English;
    public string CodexModel => _codexModelBox.Text.Trim();
    public string AgyModel => _agyModelBox.Text.Trim();
    public string DeepSeekModel => string.IsNullOrWhiteSpace(_dsModelBox.Text)?DeepSeekConfig.DefaultModel:_dsModelBox.Text.Trim();
    public string DeepSeekBaseUrl
    {
        get { try { return DeepSeekApi.NormalizeBaseUrl(_dsUrlBox.Text); } catch { return DeepSeekConfig.DefaultBaseUrl; } }
    }
    public string NewDeepSeekKey => _dsKeyBox.Password.Trim();
    public bool ClearDeepSeekKey => _clearKey && string.IsNullOrWhiteSpace(_dsKeyBox.Password);

    public SettingsWindow(int limit,int timeout,int hours,bool approve,bool approveTools,bool demo,int minutes=0,int callBudget=0,bool lockApproval=false,
        string codexModel="",string agyModel="",string deepSeekModel=DeepSeekConfig.DefaultModel,string deepSeekBaseUrl=DeepSeekConfig.DefaultBaseUrl,
        bool hasSavedKey=false,bool hasEnvKey=false,string savedKeyCipher="",string language=null)
    {
        Title=I18n.T("Settings","运行设置");
        Width=644;Height=Math.Min(760,SystemParameters.WorkArea.Height*0.92);MinHeight=480;MinWidth=560;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=BrushOf("#0E1017");Foreground=BrushOf("#E8ECF2");FontFamily=new FontFamily("Segoe UI,Microsoft YaHei UI");
        var layout=new StackPanel { Margin=new Thickness(28) };
        var skin=(Window)XamlReader.Load(XmlReader.Create(new StringReader(Layout.Xaml)));
        foreach(DictionaryEntry entry in skin.Resources) Resources.Add(entry.Key,entry.Value);
        layout.Children.Add(new TextBlock{Text="CYANHEM   /   SETTINGS",FontFamily=new FontFamily("Consolas"),FontSize=12,Foreground=BrushOf("#81DCD4"),Margin=new Thickness(0,0,0,10)});
        layout.Children.Add(new TextBlock{Text=I18n.T("Interface & Automation Limits","界面与自动化边界"),FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
        layout.Children.Add(new TextBlock{Text=I18n.T("Duration limits, batch rounds, and call budgets operate independently. Reaching any limit stops CLI/API calls safely and preserves state.","单次时限、每批轮数与总调用预算各自独立生效。触达上限或超时会自动停止 CLI 或 API 请求并保留现场。"),FontSize=12,TextWrapping=TextWrapping.Wrap,Foreground=BrushOf("#8A92A1"),Margin=new Thickness(0,0,0,12)});

        var langRow=new Grid{Margin=new Thickness(0,4,0,8)};
        langRow.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(172)});
        langRow.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(170)});
        langRow.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        langRow.Children.Add(new TextBlock{Text=I18n.T("Language / 语言","界面语言 / Language"),Foreground=BrushOf("#D8DDE7"),VerticalAlignment=VerticalAlignment.Center});
        _langBox=new ComboBox{ItemsSource=new[]{"English","简体中文"},SelectedIndex=I18n.Normalize(language??I18n.Lang)==I18n.Chinese?1:0};
        var langHint=new TextBlock{Text=I18n.T("Applies immediately after saving","保存后即时生效，无需重启"),Foreground=BrushOf("#858D9D"),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
        Grid.SetColumn(_langBox,1); Grid.SetColumn(langHint,2);
        langRow.Children.Add(_langBox); langRow.Children.Add(langHint);
        layout.Children.Add(langRow);

        _limitBox=Field(layout,I18n.T("Rounds per batch","每批执行轮数"),limit,1,24,I18n.T("Max 24 rounds; resume for next batch","最多 24 轮，之后可续跑"));
        _timeoutBox=Field(layout,I18n.T("Idle timeout (min)","无输出超时（分钟）"),timeout,5,240,I18n.T("Increase for long silent reasoning","安静处理时增大此值"));
        _hoursBox=Field(layout,I18n.T("Run limit (min)","单次时限（分钟）"),minutes>0?minutes:hours*60,1,1440,I18n.T("1–1440; paused during approval","1–1440，等待审批时停表"));
        _budgetBox=Field(layout,I18n.T("Total call budget","总调用次数预算"),callBudget,0,500,I18n.T("0 = unlimited; independent of rounds","0 为不限，区分于单次时限与轮数"));
        _approve=new CheckBox { Content=lockApproval?I18n.T("Pause after peer challenge for human approval (locked while awaiting approval)","计划评议后暂停，人工批准再实施（当前待审阅，暂不可关闭）"):I18n.T("Pause after peer challenge for human approval","计划评议后暂停，人工批准再实施"),IsChecked=approve,IsEnabled=!lockApproval,Foreground=BrushOf("#DFE3EB"),Margin=new Thickness(0,8,0,6) };
        _approveTools=new CheckBox {
            Content=I18n.T("Auto-approve all Antigravity tools and shell commands","自动批准 Antigravity 的全部工具和终端命令"),
            IsChecked=approveTools,Foreground=BrushOf("#FFBF79"),Margin=new Thickness(0,5,0,4)
        };
        _demo=new CheckBox { Content=I18n.T("Default new sessions to Offline Demo (no model calls, no file edits)","新任务默认使用本地演示（不调用模型、不修改项目）"),IsChecked=demo,Foreground=BrushOf("#DFE3EB"),Margin=new Thickness(0,5,0,6) };
        layout.Children.Add(_approve);layout.Children.Add(_approveTools);
        layout.Children.Add(new TextBlock{Text=I18n.T("Elevated risk: Antigravity may execute commands or tools outside the selected folder. Enable only for trusted tasks; confirmed before each start.","高权限：Antigravity 可能在项目文件夹之外运行命令或使用工具。仅在信任当前任务时开启。每次启动时仍会单独确认。"),TextWrapping=TextWrapping.Wrap,FontSize=10,Foreground=BrushOf("#F1AD71"),Margin=new Thickness(20,0,0,4)});
        layout.Children.Add(_demo);

        layout.Children.Add(new Border{Height=1,Background=BrushOf("#263039"),Margin=new Thickness(0,12,0,14)});
        layout.Children.Add(new TextBlock{Text=I18n.T("Models & DeepSeek API","模型与 DeepSeek API"),FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,5)});
        layout.Children.Add(new TextBlock{Text=I18n.T("DeepSeek API keys are encrypted locally using Windows DPAPI (CurrentUser), or read from DEEPSEEK_API_KEY.","DeepSeek API Key 使用当前 Windows 账户 DPAPI 加密存储于本机，也可直接通过环境变量 DEEPSEEK_API_KEY 提供。"),FontSize=11,TextWrapping=TextWrapping.Wrap,Foreground=BrushOf("#8A92A1"),Margin=new Thickness(0,0,0,10)});

        var keyRow=new Grid{Margin=new Thickness(0,4,0,6)};
        keyRow.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(148)});
        keyRow.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        keyRow.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        keyRow.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        keyRow.Children.Add(new TextBlock{Text="DeepSeek API Key",Foreground=BrushOf("#D8DDE7"),VerticalAlignment=VerticalAlignment.Center});
        _dsKeyBox=new PasswordBox{Margin=new Thickness(0,0,8,0)};
        var testBtn=new Button{Content=I18n.T("Test","测试连接"),Padding=new Thickness(10,6,10,6),FontSize=12,Margin=new Thickness(0,0,6,0)};
        var clearBtn=new Button{Content=I18n.T("Clear","清除"),Padding=new Thickness(10,6,10,6),FontSize=12,IsEnabled=hasSavedKey};
        Grid.SetColumn(_dsKeyBox,1); Grid.SetColumn(testBtn,2); Grid.SetColumn(clearBtn,3);
        keyRow.Children.Add(_dsKeyBox); keyRow.Children.Add(testBtn); keyRow.Children.Add(clearBtn);
        layout.Children.Add(keyRow);
        var keyStatus=new TextBlock{
            Text=hasSavedKey?I18n.T("Encrypted key saved (leave blank to keep; enter new key to replace)","已加密保存 API Key（留空保持不变；输入新值则覆盖）"):hasEnvKey?I18n.T("DEEPSEEK_API_KEY environment variable detected","已检测到环境变量 DEEPSEEK_API_KEY（可直接使用）"):I18n.T("No API key configured (saved encrypted via DPAPI)","尚未配置 API Key（填入后自动加密保存）"),
            FontSize=11,Foreground=BrushOf(hasSavedKey || hasEnvKey?"#82DFCD":"#91A1AF"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(148,0,0,8)
        };
        layout.Children.Add(keyStatus);

        _dsModelBox=TextField(layout,I18n.T("DeepSeek Model","DeepSeek 模型"),string.IsNullOrWhiteSpace(deepSeekModel)?DeepSeekConfig.DefaultModel:deepSeekModel);
        var presets=new WrapPanel{Margin=new Thickness(148,0,0,8)};
        foreach(string preset in new[]{"deepseek-reasoner","deepseek-chat"})
        {
            var pill=new Button{Content=preset,Padding=new Thickness(9,4,9,4),FontSize=11,Margin=new Thickness(0,0,8,0)};
            pill.Click+=(_,_)=>{ _dsModelBox.Text=preset; };
            presets.Children.Add(pill);
        }
        layout.Children.Add(presets);
        _dsUrlBox=TextField(layout,I18n.T("DeepSeek Base URL","DeepSeek 接口地址"),string.IsNullOrWhiteSpace(deepSeekBaseUrl)?DeepSeekConfig.DefaultBaseUrl:deepSeekBaseUrl);
        _codexModelBox=TextField(layout,I18n.T("Codex Model","Codex 模型（可选）"),codexModel??"",I18n.T("Blank = CLI default","留空沿用 codex CLI 默认"));
        _agyModelBox=TextField(layout,I18n.T("AGY Model","AGY 模型（可选）"),agyModel??"",I18n.T("Blank = CLI default","留空沿用 agy CLI 默认"));

        clearBtn.Click+=(_,_)=>{
            _clearKey=true; _dsKeyBox.Clear(); clearBtn.IsEnabled=false;
            keyStatus.Foreground=BrushOf("#F8BB85");
            keyStatus.Text=I18n.T("Saved DeepSeek API Key will be removed on save.","将在保存后清除本机已保存的 DeepSeek API Key。");
        };
        testBtn.Click+=async (_,_)=>{
            testBtn.IsEnabled=false;
            keyStatus.Foreground=BrushOf("#91A1AF");
            keyStatus.Text=I18n.T("Checking DeepSeek /models endpoint (0 tokens)...","正在检查 DeepSeek /models 接口（不消耗 Token）…");
            try
            {
                string key=!string.IsNullOrWhiteSpace(_dsKeyBox.Password)?_dsKeyBox.Password.Trim():(_clearKey?"":DeepSeekApi.ResolveKey(savedKeyCipher));
                var cfg=new DeepSeekConfig{ApiKey=key,BaseUrl=_dsUrlBox.Text.Trim(),Model=DeepSeekModel};
                string result=await DeepSeekApi.TestConnection(cfg,CancellationToken.None);
                keyStatus.Foreground=BrushOf("#82DFCD");
                keyStatus.Text=result;
            }
            catch(Exception error)
            {
                keyStatus.Foreground=BrushOf("#F8BB85");
                keyStatus.Text=CommandLine.Redact(error.Message);
            }
            finally { testBtn.IsEnabled=true; }
        };

        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button{Content=I18n.T("Cancel","取消"),MinWidth=88,Margin=new Thickness(0,0,10,0)};
        var save=new Button{Content=I18n.T("Save","保存设置"),Style=(Style)Resources["MainAction"],MinWidth=118};
        footer.Children.Add(cancel);footer.Children.Add(save);
        var footerBar=new Border{BorderBrush=BrushOf("#263039"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(28,14,28,18),Child=footer};
        var rootDock=new DockPanel();
        DockPanel.SetDock(footerBar,Dock.Bottom);
        rootDock.Children.Add(footerBar);
        rootDock.Children.Add(new ScrollViewer { Content=layout,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        Content=rootDock;
        cancel.Click+=(_,_)=>{DialogResult=false;};
        save.Click+=(_,_)=>{
            try { DeepSeekApi.NormalizeBaseUrl(_dsUrlBox.Text); }
            catch(Exception error)
            {
                keyStatus.Foreground=BrushOf("#F8BB85");
                keyStatus.Text=error.Message;
                return;
            }
            DialogResult=true;
        };
    }

    static TextBox Field(Panel panel,string name,int value,int minimum,int maximum,string suffix)
    {
        var row=new Grid{Margin=new Thickness(0,4,0,6)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(172)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(74)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var label=new TextBlock{Text=name,Foreground=BrushOf("#D8DDE7"),VerticalAlignment=VerticalAlignment.Center};
        var editor=new TextBox{Text=value.ToString(),MaxLength=4,Background=BrushOf("#202A34"),Padding=new Thickness(6),HorizontalContentAlignment=HorizontalAlignment.Center};
        var hint=new TextBlock{Text=suffix,Foreground=BrushOf("#858D9D"),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
        Grid.SetColumn(editor,1);Grid.SetColumn(hint,2);
        row.Children.Add(label);row.Children.Add(editor);row.Children.Add(hint);panel.Children.Add(row);return editor;
    }

    static TextBox TextField(Panel panel,string name,string value,string hintText=null)
    {
        var row=new Grid{Margin=new Thickness(0,4,0,6)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(148)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        if(hintText!=null)row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(155)});
        var label=new TextBlock{Text=name,Foreground=BrushOf("#D8DDE7"),VerticalAlignment=VerticalAlignment.Center};
        var editor=new TextBox{Text=value,MaxLength=240,Background=BrushOf("#202A34"),Padding=new Thickness(6)};
        Grid.SetColumn(editor,1);
        row.Children.Add(label);row.Children.Add(editor);
        if(hintText!=null)
        {
            var hint=new TextBlock{Text=hintText,Foreground=BrushOf("#858D9D"),FontSize=11,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
            Grid.SetColumn(hint,2);
            row.Children.Add(hint);
        }
        panel.Children.Add(row);
        return editor;
    }

    static Brush BrushOf(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
}

public sealed class CYANHEMApp
{
    [STAThread]
    public static void Main()
    {
        using(var mutex=new Mutex(true,@"Local\CYANHEM-Standalone-Single-Instance",out bool first))
        {
            if(!first){MessageBox.Show(I18n.T("CYANHEM is already running.","CYANHEM 已在运行。"),"CYANHEM",MessageBoxButton.OK,MessageBoxImage.Information);return;}
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            app.DispatcherUnhandledException+=(_,args)=>
            {
                MessageBox.Show(I18n.T("An unexpected error occurred. Local sessions were not deleted.\n\n","程序遇到异常。未主动删除本地记录。\n\n")+CommandLine.Redact(args.Exception.Message),"CYANHEM",MessageBoxButton.OK,MessageBoxImage.Warning);
                args.Handled=true;
            };
            try{app.Run(new MainWindow());}
            catch(Exception error){MessageBox.Show(I18n.T("CYANHEM failed to start.\n\n","CYANHEM 无法打开。\n\n")+CommandLine.Redact(error.Message),"CYANHEM",MessageBoxButton.OK,MessageBoxImage.Error);}
        }
    }
}
