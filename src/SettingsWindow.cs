using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CommandRing
{
    internal sealed class SettingsWindow : Window
    {
        static readonly string[] Kinds={ "app","url","key","off",InstalledApps.Kind };
        static readonly string[] TypeLabels={ "Файл .exe","HTTPS-ссылка","Сочетание","Пусто","Приложение из «Пуска»" };
        const string CustomAction="Своя комбинация…";
        const string ReadyHint="Клавиша, сочетание, боковая кнопка или нажатие колёсика.";
        const string RecordHint="Esc отменит запись. Левая и правая кнопки не назначаются.";
        const string PressModeHint="Нажми и отпусти. Кольцо останется открытым.";
        const string HoldModeHint="Держи кнопку. Отпусти над сектором, чтобы выполнить команду. Esc или отпускание в центре или мимо отменит выбор.";
        readonly TextBlock hotkeyText, hotkeyHint, editCue, error, footerHint, selectedTag, editorHint, valueLabel;
        readonly Button captureButton, actionCaptureButton, saveButton, browse;
        readonly Button gestureCaptureButton,gestureOffButton;
        readonly TextBlock gestureHint,gestureText,excludedHint,activationHint;
        readonly RadioButton pressActivation,holdActivation;
        readonly CheckBox startupUpdate,automaticUpdate;
        readonly Border updateCard,profileCard;
        readonly Grid columns;
        readonly Button updatesTab;
        bool showingUpdates;
        string[] excludedPrograms=Array.Empty<string>();
        readonly Button[] themeButtons=new Button[5];
        static readonly string[] ThemeIds={SettingsTheme.Graphite,SettingsTheme.Lilac,SettingsTheme.Cyberpunk,SettingsTheme.Emerald,SettingsTheme.Amber};
        static readonly string[] ThemeNames={"Графит","Лаванда","Киберпанк","Изумруд","Янтарь"};
        readonly TextBlock actionCaptureText,actionCaptureHint;
        readonly StackPanel actionCaptureGroup;
        readonly Ellipse captureStatus;
        readonly TextBox name, value;
        readonly ComboBox kind,key,sectorCount,profileChoice;
        readonly List<AppProfile> profiles=new List<AppProfile>();
        Slot[] generalSlots;
        int generalCount;
        int editingProfile=-1;
        bool profileAssigning;
        readonly TextBlock ringGuide;
        readonly Grid valueEditors;
        readonly DockPanel startAppDock;
        readonly TextBlock startAppName;
        readonly Button chooseStartApp;
        readonly StackPanel valueGroup;
        readonly RingSurface ring;
        readonly ScrollViewer settingsScroll;
        readonly Grid previewStage;
        readonly Viewbox previewBox;
        readonly StackPanel ringCountRow;
        readonly TextBlock mapTitle,mapInfo;
        readonly Border commandEditorCard,appearanceEditorCard,shortcutCard;
        readonly Button commandsTab,appearanceTab,resetCommandsButton;
        readonly Slider[] appearanceSliders=new Slider[4];
        readonly TextBlock[] appearanceNumbers=new TextBlock[4];
        Button resetAppearanceButton;
        RingAppearance appearance;
        bool showingAppearance,assigningAppearance;
        readonly string originalBinding,originalGestureBinding;
        readonly Func<RingConfig,string> save;
        SectorDraft[] sectors;
        Slot[] previews;
        string binding,themeId,gestureBinding;
        int selected,activeCount;
        bool capturing,actionRecording,gestureRecording,customArming,assigning;
        Key awaitingRelease=Key.None;

        internal SettingsWindow(RingConfig config,bool hotkeyActive,Func<RingConfig,string> save,bool gestureAvailable=true)
        {
            this.save=save;appearance=config.EffectiveAppearance;
            originalBinding=config.Hotkey;originalGestureBinding=config.GestureHotkey;
            Title="Кольцо команд · Настройки";
            Width=860; Height=706; MinWidth=512; MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterScreen; FontFamily=new FontFamily("Segoe UI"); FontSize=13;
            UseLayoutRounding=true; SnapsToDevicePixels=true;
            SourceInitialized+=(_,__)=>UpdateNativeTheme();

            var root=new Grid();
            Ref(root,Panel.BackgroundProperty,"Window");
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});

            var header=new Grid {Margin=new Thickness(25,18,25,15)};
            header.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(46)});
            header.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(0.82,GridUnitType.Star)});
            header.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1.18,GridUnitType.Star)});
            var tile=new Border {Width=38,Height=38,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
            Ref(tile,Border.BackgroundProperty,"Active"); Ref(tile,Border.BorderBrushProperty,"Line");
            tile.Child=RingMark(); header.Children.Add(tile);
            var identity=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            identity.Children.Add(Label("Кольцо команд",23,"Text",FontWeights.SemiBold));
            identity.Children.Add(Label("Настройки меню быстрого доступа",12,"Muted"));
            Place(header,identity,1);
            var themes=new WrapPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,
                HorizontalAlignment=HorizontalAlignment.Right};
            var themeLabel=Label("Тема",12,"Muted"); themeLabel.VerticalAlignment=VerticalAlignment.Center;
            themeLabel.Margin=new Thickness(0,0,6,0); themes.Children.Add(themeLabel);
            for(int i=0;i<ThemeIds.Length;i++)
            {
                string id=ThemeIds[i];
                var button=MakeButton(ThemeNames[i],()=>SetTheme(id));
                button.Padding=new Thickness(9,4,9,4);button.MinHeight=30;button.Margin=new Thickness(4,2,0,2);
                themeButtons[i]=button;themes.Children.Add(button);
            }
            Place(header,themes,2); root.Children.Add(header);

            var body=new StackPanel {Margin=new Thickness(25,0,25,2)};
            var scroller=new ScrollViewer {Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false};
            settingsScroll=scroller;
            Grid.SetRow(scroller,1); root.Children.Add(scroller);

            var tabs=new StackPanel {Orientation=Orientation.Horizontal};
            commandsTab=MakeButton("Команды",()=>ShowSettingsTab(false));appearanceTab=MakeButton("Внешний вид",()=>ShowSettingsTab(true));
            updatesTab=MakeButton("Обновления",()=>ShowSettingsTab(false,true));
            commandsTab.Padding=appearanceTab.Padding=updatesTab.Padding=new Thickness(13,5,13,5);
            commandsTab.MinHeight=appearanceTab.MinHeight=updatesTab.MinHeight=34;
            updatesTab.Margin=appearanceTab.Margin=new Thickness(6,0,0,0);
            AutomationProperties.SetAutomationId(commandsTab,"RingSettingsCommands");
            AutomationProperties.SetAutomationId(appearanceTab,"RingSettingsAppearance");
            AutomationProperties.SetAutomationId(updatesTab,"RingSettingsUpdates");
            tabs.Children.Add(commandsTab);tabs.Children.Add(appearanceTab);tabs.Children.Add(updatesTab);body.Children.Add(tabs);

            var hotCard=new Grid {Margin=new Thickness(15,13,15,12)};
            for(int i=0;i<6;i++)hotCard.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            hotCard.ColumnDefinitions.Add(new ColumnDefinition());
            hotCard.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            var hotCopy=new StackPanel {Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Center};
            hotCopy.Children.Add(Label("Вызов кольца",15,"Text",FontWeights.SemiBold));
            hotkeyHint=Label(ReadyHint,12,"Muted"); hotkeyHint.Margin=new Thickness(0,4,0,0);
            AutomationProperties.SetLiveSetting(hotkeyHint,AutomationLiveSetting.Polite);
            hotCopy.Children.Add(hotkeyHint); hotCard.Children.Add(hotCopy);
            var hotFace=new DockPanel {LastChildFill=true};
            captureStatus=new Ellipse {Width=7,Height=7,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,0)};
            DockPanel.SetDock(captureStatus,Dock.Left); hotFace.Children.Add(captureStatus);
            editCue=Label("Изменить",11,"Quiet"); editCue.VerticalAlignment=VerticalAlignment.Center; editCue.Margin=new Thickness(9,0,0,0);
            DockPanel.SetDock(editCue,Dock.Right); hotFace.Children.Add(editCue);
            hotkeyText=Label("",13,"Text",FontWeights.SemiBold); hotkeyText.TextWrapping=TextWrapping.NoWrap; hotFace.Children.Add(hotkeyText);
            captureButton=MakeButton(hotFace,ArmCapture);
            captureButton.Width=216; captureButton.Height=40; captureButton.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            captureButton.ToolTip="Нажмите, чтобы записать новую кнопку или комбинацию";
            Place(hotCard,captureButton,1);
            var modeCopy=new StackPanel {Margin=new Thickness(0,9,12,0),VerticalAlignment=VerticalAlignment.Center};
            var modeLabel=Label("Режим вызова",12,"Text",FontWeights.SemiBold);modeCopy.Children.Add(modeLabel);
            activationHint=Label(PressModeHint,12,"Muted");activationHint.Margin=new Thickness(0,3,0,0);
            AutomationProperties.SetLiveSetting(activationHint,AutomationLiveSetting.Polite);
            modeCopy.Children.Add(activationHint);Grid.SetRow(modeCopy,1);hotCard.Children.Add(modeCopy);

            var modePicker=new Grid {Width=216,Margin=new Thickness(0,9,0,0),VerticalAlignment=VerticalAlignment.Center};
            modePicker.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(96)});
            modePicker.ColumnDefinitions.Add(new ColumnDefinition());
            AutomationProperties.SetLabeledBy(modePicker,modeLabel);
            AutomationProperties.SetAutomationId(modePicker,"RingActivationMode");
            pressActivation=MakeActivationChoice("По нажатию","RingActivationPress",PressModeHint);
            holdActivation=MakeActivationChoice("Пока удерживаю","RingActivationHold",HoldModeHint);
            holdActivation.Margin=new Thickness(5,0,0,0);
            modePicker.Children.Add(pressActivation);Place(modePicker,holdActivation,1);
            pressActivation.Checked+=(_,__)=>ActivationModeChanged(false);
            holdActivation.Checked+=(_,__)=>ActivationModeChanged(true);
            Grid.SetRow(modePicker,1);Place(hotCard,modePicker,1);

            var rule=new Border {Height=1,Margin=new Thickness(0,9,0,9)};
            Ref(rule,Border.BackgroundProperty,"Line");Grid.SetColumnSpan(rule,2);Grid.SetRow(rule,2);hotCard.Children.Add(rule);
            var gestureCopy=new StackPanel {Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Center};
            gestureCopy.Children.Add(Label("Жест удержания",15,"Text",FontWeights.SemiBold));
            gestureHint=Label("",12,"Muted");gestureHint.Margin=new Thickness(0,4,0,0);
            AutomationProperties.SetLiveSetting(gestureHint,AutomationLiveSetting.Polite);
            gestureCopy.Children.Add(gestureHint);Grid.SetRow(gestureCopy,3);hotCard.Children.Add(gestureCopy);

            var gestureControls=new DockPanel {LastChildFill=true,Width=216,VerticalAlignment=VerticalAlignment.Center};
            gestureOffButton=MakeButton("Отключить",()=>
            {
                if(capturing || customArming)FinishCapture(null);
                gestureBinding=null;UpdateGestureCapture();
            });
            gestureOffButton.Padding=new Thickness(7,3,7,3);
            gestureOffButton.Margin=new Thickness(5,0,0,0);
            DockPanel.SetDock(gestureOffButton,Dock.Right);gestureControls.Children.Add(gestureOffButton);
            gestureText=Label("",12,"Text",FontWeights.SemiBold);gestureText.TextWrapping=TextWrapping.NoWrap;
            gestureCaptureButton=MakeButton(gestureText,ArmGestureCapture);
            gestureCaptureButton.HorizontalContentAlignment=HorizontalAlignment.Left;
            gestureCaptureButton.Padding=new Thickness(9,4,9,4);
            gestureCaptureButton.Height=36;
            gestureCaptureButton.ToolTip="Mouse4, Mouse5 или колёсико. Можно добавить Ctrl, Alt или Shift.";
            gestureControls.Children.Add(gestureCaptureButton);
            Grid.SetRow(gestureControls,3);Place(hotCard,gestureControls,1);

            var exclusionRule=new Border {Height=1,Margin=new Thickness(0,9,0,9)};
            Ref(exclusionRule,Border.BackgroundProperty,"Line");
            Grid.SetColumnSpan(exclusionRule,2);Grid.SetRow(exclusionRule,4);hotCard.Children.Add(exclusionRule);
            var exclusionCopy=new StackPanel {Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Center};
            exclusionCopy.Children.Add(Label("Исключения приложений",15,"Text",FontWeights.SemiBold));
            excludedHint=Label("",12,"Muted");excludedHint.Margin=new Thickness(0,4,0,0);
            AutomationProperties.SetLiveSetting(excludedHint,AutomationLiveSetting.Polite);
            exclusionCopy.Children.Add(excludedHint);Grid.SetRow(exclusionCopy,5);hotCard.Children.Add(exclusionCopy);
            var editExclusions=MakeButton("Настроить…",EditExclusions);
            editExclusions.Width=216;editExclusions.Height=36;
            AutomationProperties.SetName(editExclusions,"Настроить исключения приложений");
            Grid.SetRow(editExclusions,5);Place(hotCard,editExclusions,1);

            shortcutCard=Card(hotCard);shortcutCard.Margin=new Thickness(0,13,0,0);

            var profileRow=new Grid {Margin=new Thickness(15,10,15,10)};
            profileRow.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            profileRow.ColumnDefinitions.Add(new ColumnDefinition());
            profileRow.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            var profileLabel=Label("Профиль",14,"Text",FontWeights.SemiBold);
            profileLabel.VerticalAlignment=VerticalAlignment.Center;
            profileLabel.Margin=new Thickness(0,0,12,0);
            profileRow.Children.Add(profileLabel);
            profileChoice=new ComboBox {MinHeight=36,Margin=new Thickness(0,0,8,0)};
            RefStyle(profileChoice,typeof(ComboBox));
            AutomationProperties.SetName(profileChoice,"Профиль команд");
            profileChoice.ToolTip="Общий набор или команды для выбранного приложения";
            Place(profileRow,profileChoice,1);
            Place(profileRow,MakeButton("Приложения…",EditProfiles),2);
            profileCard=Card(profileRow);profileCard.Margin=new Thickness(0,13,0,0);
            body.Children.Add(profileCard);

            columns=new Grid {Margin=new Thickness(0,13,0,0)};
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(0.9,GridUnitType.Star)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(12)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1.1,GridUnitType.Star)});
            var map=new StackPanel {Margin=new Thickness(17,14,17,13)};
            var mapHead=new Grid();
            mapHead.ColumnDefinitions.Add(new ColumnDefinition());
            mapHead.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            mapTitle=Label("Секторы",16,"Text",FontWeights.SemiBold);mapHead.Children.Add(mapTitle);
            var countRow=new StackPanel {Orientation=Orientation.Horizontal};ringCountRow=countRow;
            var countLabel=Label("Количество",12,"Muted");countLabel.VerticalAlignment=VerticalAlignment.Center;
            countLabel.Margin=new Thickness(0,0,7,0);countRow.Children.Add(countLabel);
            sectorCount=new ComboBox {ItemsSource=Enumerable.Range(RingConfig.MinActiveSlots,
                RingConfig.MaxActiveSlots-RingConfig.MinActiveSlots+1).ToArray(),Width=56,MinHeight=27};
            RefStyle(sectorCount,typeof(ComboBox));
            AutomationProperties.SetName(sectorCount,"Количество активных секторов");
            sectorCount.ToolTip="От 3 до 12. Команды скрытых секторов сохраняются.";
            countRow.Children.Add(sectorCount);Place(mapHead,countRow,1);map.Children.Add(mapHead);
            mapInfo=Label("Выберите сектор. Скрытые команды сохраняются.",12,"Muted");
            mapInfo.Margin=new Thickness(0,3,0,4); map.Children.Add(mapInfo);
            ring=new RingSurface(config.Slots,true,SettingsTheme.Resolve(config.Theme),settingsPreview:true,activeCount:config.ActiveCount)
                {Width=RingWindow.Side,Height=RingWindow.Side};
            ring.Pick=SelectSector;
            AutomationProperties.SetName(ring,"Выбор сектора кольца. Стрелки или цифры от 1 до 8 выбирают сектор для редактирования.");
            previewStage=new Grid {Height=302,ClipToBounds=true};
            previewBox=new Viewbox {Child=ring,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center};
            previewStage.Children.Add(previewBox);
            previewStage.SizeChanged+=(_,__)=>ResizeAppearancePreview();
            map.Children.Add(previewStage);
            ringGuide=Label("",11,"Quiet");
            ringGuide.TextAlignment=TextAlignment.Center; ringGuide.Margin=new Thickness(0,5,0,0);
            map.Children.Add(ringGuide);
            columns.Children.Add(Card(map));

            var editor=new StackPanel {Margin=new Thickness(17,14,17,13)};
            var editHead=new Grid();
            editHead.ColumnDefinitions.Add(new ColumnDefinition());
            editHead.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            editHead.Children.Add(Label("Настройка сектора",16,"Text",FontWeights.SemiBold));
            var badge=new Border {Padding=new Thickness(8,3,8,3),CornerRadius=new CornerRadius(5),VerticalAlignment=VerticalAlignment.Center};
            Ref(badge,Border.BackgroundProperty,"Active");
            selectedTag=Label("",11,"Accent",FontWeights.SemiBold); selectedTag.FontFamily=new FontFamily("Consolas");
            AutomationProperties.SetLiveSetting(selectedTag,AutomationLiveSetting.Polite);
            badge.Child=selectedTag; Place(editHead,badge,1); editor.Children.Add(editHead);
            var context=Label("Название, тип и команда для выбранной позиции.",12,"Muted");
            context.Margin=new Thickness(0,3,0,12); editor.Children.Add(context);

            name=new TextBox {MaxLength=18,MinHeight=36}; RefStyle(name,typeof(TextBox));
            AutomationProperties.SetName(name,"Название выбранного сектора");
            editor.Children.Add(FieldGroup("Название",name,0));

            kind=new ComboBox {ItemsSource=TypeLabels,MinHeight=36}; RefStyle(kind,typeof(ComboBox));
            AutomationProperties.SetName(kind,"Тип команды выбранного сектора");
            editor.Children.Add(FieldGroup("Действие",kind,11));

            valueEditors=new Grid();
            var valueDock=new DockPanel();
            value=new TextBox {MaxLength=3000,MinHeight=36}; RefStyle(value,typeof(TextBox));
            AutomationProperties.SetName(value,"Нажмите для ввода пути или адреса выбранного сектора");
            browse=MakeButton("Выбрать…",Browse); browse.Margin=new Thickness(6,0,0,0);
            DockPanel.SetDock(browse,Dock.Right); valueDock.Children.Add(browse); valueDock.Children.Add(value);
            valueEditors.Children.Add(valueDock);
            startAppDock=new DockPanel {Visibility=Visibility.Collapsed};
            chooseStartApp=MakeButton("Выбрать…",ChooseStartApp);
            chooseStartApp.Margin=new Thickness(6,0,0,0);
            DockPanel.SetDock(chooseStartApp,Dock.Right);
            startAppDock.Children.Add(chooseStartApp);
            startAppName=Label("",13,"Text");
            startAppName.VerticalAlignment=VerticalAlignment.Center;
            startAppName.TextWrapping=TextWrapping.NoWrap;startAppName.TextTrimming=TextTrimming.CharacterEllipsis;
            var appField=new Border {Child=startAppName,CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),
                MinHeight=36,Padding=new Thickness(9,0,9,0)};
            appField.SetResourceReference(Border.BackgroundProperty,"Field");
            Ref(appField,Border.BorderBrushProperty,"Line");
            startAppDock.Children.Add(appField);
            valueEditors.Children.Add(startAppDock);
            key=new ComboBox {ItemsSource=Rules.Keys.Keys.Concat(new[]{CustomAction}).ToArray(),MinHeight=36}; RefStyle(key,typeof(ComboBox));
            AutomationProperties.SetName(key,"Клавиши команды выбранного сектора"); valueEditors.Children.Add(key);
            valueGroup=new StackPanel {Margin=new Thickness(0,11,0,0)};
            valueLabel=Label("Команда",12,"Muted",FontWeights.SemiBold); valueLabel.Margin=new Thickness(0,0,0,5);
            valueGroup.Children.Add(valueLabel); valueGroup.Children.Add(valueEditors);
            actionCaptureGroup=new StackPanel {Margin=new Thickness(0,7,0,0)};
            actionCaptureText=Label("",13,"Text",FontWeights.SemiBold);
            actionCaptureButton=MakeButton(actionCaptureText,ArmActionCapture);
            actionCaptureButton.HorizontalContentAlignment=HorizontalAlignment.Left;
            actionCaptureButton.ToolTip="Нажмите клавишу или сочетание только после запуска записи";
            actionCaptureHint=Label("",11,"Quiet");actionCaptureHint.Margin=new Thickness(0,4,0,0);
            AutomationProperties.SetLiveSetting(actionCaptureHint,AutomationLiveSetting.Polite);
            actionCaptureGroup.Children.Add(actionCaptureButton);actionCaptureGroup.Children.Add(actionCaptureHint);
            valueGroup.Children.Add(actionCaptureGroup); editor.Children.Add(valueGroup);
            var divider=new Border {Height=1,Margin=new Thickness(0,15,0,11)};
            Ref(divider,Border.BackgroundProperty,"Line"); editor.Children.Add(divider);
            editorHint=Label("",12,"Quiet"); editor.Children.Add(editorHint);
            commandEditorCard=Card(editor);appearanceEditorCard=BuildAppearanceCard();
            Place(columns,commandEditorCard,2);Place(columns,appearanceEditorCard,2);
            body.Children.Add(columns);body.Children.Add(shortcutCard);

            var updates=new StackPanel {Margin=new Thickness(15,13,15,12)};
            updates.Children.Add(Label("Обновления",15,"Text",FontWeights.SemiBold));
            startupUpdate=UpdateOption("Проверять обновления при запуске","CheckUpdatesAtStartup");
            automaticUpdate=UpdateOption("Автоматически устанавливать обновления","AutoInstallUpdates");
            startupUpdate.IsChecked=!config.DisableUpdateCheck;automaticUpdate.IsChecked=config.AutoUpdate;
            updates.Children.Add(startupUpdate);updates.Children.Add(automaticUpdate);
            var updateHint=Label("По умолчанию кольцо только уведомляет о новой версии. При включённой автоустановке оно обновится во время простоя, не меняя ваши команды. Проверка вручную доступна из трея.",12,"Muted");
            updateHint.Margin=new Thickness(0,7,0,0);updates.Children.Add(updateHint);
            updateCard=Card(updates);updateCard.Margin=new Thickness(0,10,0,0);body.Children.Add(updateCard);

            var footer=new Grid {Margin=new Thickness(25,9,25,16)};
            footer.ColumnDefinitions.Add(new ColumnDefinition());
            footer.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            var footCopy=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,13,0)};
            error=Label("",12,"Warn"); error.Visibility=Visibility.Collapsed;
            AutomationProperties.SetLiveSetting(error,AutomationLiveSetting.Assertive);
            footerHint=Label("Изменения вступят в силу после сохранения",12,"Quiet");
            footCopy.Children.Add(footerHint); footCopy.Children.Add(error); footer.Children.Add(footCopy);
            var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            resetCommandsButton=MakeButton("По умолчанию",ResetCommands);
            buttons.Children.Add(resetCommandsButton);
            buttons.Children.Add(MakeButton("Отмена",Close));
            saveButton=MakeButton("Сохранить",TrySave,true); buttons.Children.Add(saveButton);
            foreach(Button button in buttons.Children) button.Margin=new Thickness(7,0,0,0);
            Place(footer,buttons,1); Grid.SetRow(footer,2); root.Children.Add(footer);
            Content=root;
            Set(config);ShowSettingsTab(false);RefreshAppearance();
            if(!hotkeyActive) ShowError("Текущая привязка недоступна. Кольцо можно открыть из трея.");
            else if(!gestureAvailable) ShowError("Windows не подключила кнопку жеста. Обычный вызов доступен.");

            profileChoice.SelectionChanged+=(_,__)=>
            {
                if(!profileAssigning && profileChoice.SelectedIndex>=0)
                    SwitchProfile(profileChoice.SelectedIndex-1);
            };
            sectorCount.SelectionChanged+=(_,__)=>
            {
                if(!assigning && sectorCount.SelectedItem is int count)ChangeActiveCount(count);
            };
            name.TextChanged+=(_,__)=>EditorChanged();
            value.TextChanged+=(_,__)=>EditorChanged();
            key.SelectionChanged+=(_,__)=>ActionChoiceChanged();
            kind.SelectionChanged+=(_,__)=>
            {
                if(assigning)return;
                ReadEditor();
                sectors[selected].Kind=kind.SelectedIndex>=0?Kinds[kind.SelectedIndex]:"off";
                LoadEditor();
                RefreshPreview();
            };
            PreviewKeyDown+=OnCaptureKey;
            PreviewKeyUp+=(_,e)=>{if(awaitingRelease!=Key.None && ActualKey(e)==awaitingRelease){awaitingRelease=Key.None;e.Handled=true;}};
            PreviewMouseDown+=OnCaptureMouse;
            captureButton.LostKeyboardFocus+=(_,__)=>{if(capturing && !actionRecording && !gestureRecording) FinishCapture(null);awaitingRelease=Key.None;};
            actionCaptureButton.LostKeyboardFocus+=(_,__)=>{if(capturing && actionRecording) FinishCapture(null);awaitingRelease=Key.None;};
            gestureCaptureButton.LostKeyboardFocus+=(_,__)=>{if(capturing && gestureRecording)FinishCapture(null);awaitingRelease=Key.None;};
            Deactivated+=(_,__)=>{if(capturing || customArming) FinishCapture(null);awaitingRelease=Key.None;};
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

        void UpdateNativeTheme()
        {
            var hwnd=new WindowInteropHelper(this).Handle;
            if(hwnd==IntPtr.Zero)return;
            int dark=themeId==SettingsTheme.Lilac?0:1;
            if(DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int))!=0) DwmSetWindowAttribute(hwnd,19,ref dark,sizeof(int));
        }

        static void Ref(FrameworkElement e,DependencyProperty p,string color)=>e.SetResourceReference(p,"Cr"+color);
        static void RefStyle(FrameworkElement e,object key)=>e.SetResourceReference(StyleProperty,key);

        static Canvas RingMark()
        {
            var mark=new Canvas {Width=26,Height=26,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            var outline=new Ellipse {Width=18,Height=18,StrokeThickness=1}; Ref(outline,Shape.StrokeProperty,"Quiet");
            Canvas.SetLeft(outline,4);Canvas.SetTop(outline,4);mark.Children.Add(outline);
            for(int i=0;i<8;i++)
            {
                double a=i*Math.PI/4;
                var dot=new Ellipse {Width=i==0?4:3,Height=i==0?4:3};
                Ref(dot,Shape.FillProperty,i==0?"Accent":"Muted");
                Canvas.SetLeft(dot,13+Math.Sin(a)*9-dot.Width/2);
                Canvas.SetTop(dot,13-Math.Cos(a)*9-dot.Height/2);mark.Children.Add(dot);
            }
            return mark;
        }

        static Border Card(UIElement child)
        {
            var card=new Border {Child=child,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(11)};
            Ref(card,Border.BackgroundProperty,"Panel"); Ref(card,Border.BorderBrushProperty,"Line");return card;
        }
        static TextBlock Label(string text,double size,string color,FontWeight? weight=null)
        {
            var label=new TextBlock {Text=text,FontSize=size,FontWeight=weight??FontWeights.Normal,TextWrapping=TextWrapping.Wrap};
            Ref(label,TextBlock.ForegroundProperty,color);return label;
        }

        static StackPanel FieldGroup(string label,UIElement child,double gap)
        {
            var panel=new StackPanel {Margin=new Thickness(0,gap,0,0)};
            var l=Label(label,12,"Muted",FontWeights.SemiBold); l.Margin=new Thickness(0,0,0,5);
            panel.Children.Add(l);panel.Children.Add(child);return panel;
        }

        static Button MakeButton(object content,Action click,bool primary=false)
        {
            var button=new Button {Content=content};
            RefStyle(button,primary?"RingPrimary":"RingButton");
            button.Click+=(_,__)=>click();
            return button;
        }

        static CheckBox UpdateOption(string caption,string id)
        {
            var cb=new CheckBox {Content=caption,Margin=new Thickness(0,8,0,0),VerticalContentAlignment=VerticalAlignment.Center};
            Ref(cb,Control.ForegroundProperty,"Text");AutomationProperties.SetAutomationId(cb,id);
            return cb;
        }

        static void Place(Grid grid,UIElement child,int col) {Grid.SetColumn(child,col);grid.Children.Add(child);}

        static RadioButton MakeActivationChoice(string caption,string id,string hint)
        {
            var choice=new RadioButton {Content=caption,MinHeight=36,Padding=new Thickness(4,4,4,4),
                FontSize=12,FontWeight=FontWeights.SemiBold,
                HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
                Template=ActivationChoiceTemplate.Value,ToolTip=hint};
            AutomationProperties.SetAutomationId(choice,id);
            AutomationProperties.SetHelpText(choice,hint);
            Ref(choice,ForegroundProperty,"Text");
            return choice;
        }

        static readonly Lazy<ControlTemplate> ActivationChoiceTemplate=new Lazy<ControlTemplate>(()=>
            (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                  xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type RadioButton}'>
                  <Border x:Name='surface' Background='{DynamicResource CrButton}' BorderBrush='{DynamicResource CrLine}'
                          BorderThickness='1' CornerRadius='7' Padding='{TemplateBinding Padding}'>
                    <ContentPresenter x:Name='caption' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
                          VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                      <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource HoverBorder}'/>
                    </Trigger>
                    <Trigger Property='IsChecked' Value='True'>
                      <Setter TargetName='surface' Property='Background' Value='{DynamicResource CrActive}'/>
                      <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource CrAccent}'/>
                      <Setter TargetName='caption' Property='TextBlock.Foreground' Value='{DynamicResource CrAccent}'/>
                    </Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'>
                      <Setter TargetName='surface' Property='BorderThickness' Value='2'/>
                      <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource CrAccent}'/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>"));

        void ActivationModeChanged(bool hold)
        {
            if(capturing || customArming)FinishCapture(null);
            activationHint.Text=hold?HoldModeHint:PressModeHint;
        }

        Border BuildAppearanceCard()
        {
            var pane=new StackPanel {Margin=new Thickness(17,14,17,13)};
            pane.Children.Add(Label("Внешний вид кольца",16,"Text",FontWeights.SemiBold));
            var context=Label("Слева виден результат. Изменения общие для всех профилей.",12,"Muted");
            context.Margin=new Thickness(0,4,0,9);pane.Children.Add(context);
            pane.Children.Add(AppearanceField(0,"Размер",RingAppearance.MinSize,RingAppearance.MaxSize,appearance.SizePercent,
                "Размер открытого кольца относительно исходного диаметра 340 DIP."));
            pane.Children.Add(AppearanceField(1,"Скругление",RingAppearance.MinCorner,RingAppearance.MaxCorner,appearance.CornerRadius,
                "Скругление углов секторов в DIP. 0 — исходная форма."));
            pane.Children.Add(AppearanceField(2,"Зазоры",RingAppearance.MinGap,RingAppearance.MaxGap,appearance.GapPercent,
                "Расстояние между секторами относительно исходного зазора."));
            pane.Children.Add(AppearanceField(3,"Прозрачность",RingAppearance.MinOpacity,RingAppearance.MaxOpacity,appearance.OpacityPercent,
                "100% — без прозрачности; меньшее значение пропускает фон."));
            var rule=new Border {Height=1,Margin=new Thickness(0,10,0,9)};
            Ref(rule,Border.BackgroundProperty,"Line");pane.Children.Add(rule);
            resetAppearanceButton=MakeButton("Сбросить внешний вид",ResetAppearance);
            resetAppearanceButton.HorizontalAlignment=HorizontalAlignment.Left;
            resetAppearanceButton.ToolTip="Вернуть 100%, 0 DIP, 100% и 100%; команды, профили и тема останутся как есть.";
            AutomationProperties.SetAutomationId(resetAppearanceButton,"ResetRingAppearance");
            pane.Children.Add(resetAppearanceButton);
            return Card(pane);
        }

        UIElement AppearanceField(int index,string caption,int min,int max,int value,string help)
        {
            var field=new StackPanel {Margin=new Thickness(0,7,0,1)};
            var line=new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            var label=Label(caption,13,"Text",FontWeights.SemiBold);
            label.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(label);
            var stat=new Border {CornerRadius=new CornerRadius(5),Padding=new Thickness(6,2,6,2),Margin=new Thickness(4,0,0,0)};
            Ref(stat,Border.BackgroundProperty,"Active");
            var number=Label("",11,"Accent",FontWeights.SemiBold);
            number.TextWrapping=TextWrapping.NoWrap;stat.Child=number;appearanceNumbers[index]=number;
            Place(line,stat,1);field.Children.Add(line);
            var slider=new Slider {Minimum=min,Maximum=max,Value=value,Height=27,Orientation=Orientation.Horizontal,
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,TickFrequency=1,SmallChange=1,LargeChange=5,
                Template=AppearanceTrack.Value,ToolTip=help};
            AutomationProperties.SetName(slider,caption);
            AutomationProperties.SetHelpText(slider,help);
            AutomationProperties.SetAutomationId(slider,new[]{"RingAppearanceSize","RingAppearanceCorners","RingAppearanceGaps","RingAppearanceOpacity"}[index]);
            appearanceSliders[index]=slider;
            slider.ValueChanged+=(_,__)=>ReadAppearanceSliders();
            field.Children.Add(slider);
            return field;
        }

        static readonly Lazy<ControlTemplate> AppearanceTrack=new Lazy<ControlTemplate>(()=>
            (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                  xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Slider}'>
                     <Grid Background='Transparent'>
                      <Border Height='4' CornerRadius='2' Background='{DynamicResource CrLine}' VerticalAlignment='Center'/>
                      <Track x:Name='PART_Track' Orientation='Horizontal'>
                       <Track.DecreaseRepeatButton>
                        <RepeatButton Command='{x:Static Slider.DecreaseLarge}' Focusable='False'>
                         <RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'>
                           <Grid Background='Transparent'><Border Height='4' CornerRadius='2' Background='{DynamicResource CrAccent}' VerticalAlignment='Center'/></Grid>
                         </ControlTemplate></RepeatButton.Template>
                        </RepeatButton>
                       </Track.DecreaseRepeatButton>
                       <Track.Thumb>
                        <Thumb Width='16' Height='16'>
                         <Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>
                          <Border x:Name='Dot' CornerRadius='8' Background='{DynamicResource CrAccent}' BorderBrush='{DynamicResource CrPanel}' BorderThickness='1'/>
                          <ControlTemplate.Triggers>
                           <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Dot' Property='BorderBrush' Value='{DynamicResource CrText}'/></Trigger>
                          </ControlTemplate.Triggers>
                         </ControlTemplate></Thumb.Template>
                        </Thumb>
                       </Track.Thumb>
                       <Track.IncreaseRepeatButton>
                        <RepeatButton Command='{x:Static Slider.IncreaseLarge}' Focusable='False'>
                         <RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'><Grid Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                        </RepeatButton>
                       </Track.IncreaseRepeatButton>
                      </Track>
                     </Grid>
                   </ControlTemplate>"));

        void ReadAppearanceSliders()
        {
            if(assigningAppearance||appearanceSliders.Any(s=>s==null))return;
            appearance.SizePercent=(int)Math.Round(appearanceSliders[0].Value);
            appearance.CornerRadius=(int)Math.Round(appearanceSliders[1].Value);
            appearance.GapPercent=(int)Math.Round(appearanceSliders[2].Value);
            appearance.OpacityPercent=(int)Math.Round(appearanceSliders[3].Value);
            RefreshAppearance();
        }

        void ResetAppearance()
        {
            appearance=RingAppearance.Defaults();
            assigningAppearance=true;
            try
            {
                appearanceSliders[0].Value=appearance.SizePercent;appearanceSliders[1].Value=appearance.CornerRadius;
                appearanceSliders[2].Value=appearance.GapPercent;appearanceSliders[3].Value=appearance.OpacityPercent;
            }
            finally{assigningAppearance=false;}
            RefreshAppearance();
        }

        void RefreshAppearance()
        {
            if(appearanceNumbers.Any(n=>n==null))return;
            int side=(int)Math.Round(RingWindow.Side*appearance.SizePercent/100.0);
            appearanceNumbers[0].Text=appearance.SizePercent+"% · "+side+" DIP";
            appearanceNumbers[1].Text=appearance.CornerRadius+" DIP";
            appearanceNumbers[2].Text=appearance.GapPercent+"%";
            appearanceNumbers[3].Text=appearance.OpacityPercent+"%";
            ring.SetAppearance(appearance.Copy());
            ResizeAppearancePreview();
        }

        void ResizeAppearancePreview()
        {
            double width=previewStage.ActualWidth>0?previewStage.ActualWidth:282;
            // Keep the 80..150% ratio in a stable frame so neither card nor geometry jumps.
            double cap=Math.Min(302,Math.Max(1,width));
            if(Math.Abs(previewStage.Height-cap)>0.05)previewStage.Height=cap;
            double side=Math.Round(cap*appearance.SizePercent/RingAppearance.MaxSize,1);
            if(Math.Abs(previewBox.Width-side)>0.05||double.IsNaN(previewBox.Width))previewBox.Width=previewBox.Height=side;
        }

        void ShowSettingsTab(bool looks,bool updates=false)
        {
            bool changed=showingAppearance!=looks || showingUpdates!=updates;
            if(changed)
            {
                if(capturing||customArming)FinishCapture(null);
                if(sectors!=null)ReadEditor();
            }
            showingAppearance=looks;showingUpdates=updates;
            profileCard.Visibility=columns.Visibility=updates?Visibility.Collapsed:Visibility.Visible;
            var commandVisibility=(looks || updates)?Visibility.Collapsed:Visibility.Visible;
            commandEditorCard.Visibility=commandVisibility;
            shortcutCard.Visibility=commandVisibility;
            updateCard.Visibility=updates?Visibility.Visible:Visibility.Collapsed;
            ringCountRow.Visibility=commandVisibility;
            resetCommandsButton.Visibility=commandVisibility;
            appearanceEditorCard.Visibility=looks?Visibility.Visible:Visibility.Collapsed;
            mapTitle.Text=looks?"Предпросмотр":"Секторы";
            mapInfo.Text=looks?"Смотри изменения вживую.":"Выбери сектор. Скрытые команды сохраняются.";
            MarkSettingsTab(commandsTab,!looks&&!updates);MarkSettingsTab(appearanceTab,looks);MarkSettingsTab(updatesTab,updates);
            UpdateSectionHints();
            if(changed)settingsScroll.ScrollToTop();
        }

        static void MarkSettingsTab(Button button,bool current)
        {
            Ref(button,BackgroundProperty,current?"Active":"Button");Ref(button,BorderBrushProperty,current?"Accent":"Line");
            Ref(button,ForegroundProperty,current?"Accent":"Text");
            AutomationProperties.SetItemStatus(button,current?"Открытая вкладка":"Доступная вкладка");
        }

        void UpdateSectionHints()
        {
            if(showingUpdates){footerHint.Text="Настройки обновлений вступят в силу после сохранения.";return;}
            if(showingAppearance)
            {
                ringGuide.Text="Предпросмотр вписывается в панель; масштаб кольца меняется пропорционально.";
                footerHint.Text="Внешний вид применяется после сохранения.";
            }
            else
            {
                ringGuide.Text=activeCount>9?"1–9 на клавиатуре; 10–12 доступны стрелками и мышью":
                    "Клавиши 1–"+activeCount+" выбирают сектор.";
                footerHint.Text="Секторов: "+activeCount+" · изменения применяются после сохранения";
            }
        }


        void SetTheme(string id)
        {
            themeId=SettingsTheme.Normalize(id);
            var theme=SettingsTheme.Resolve(themeId);
            var r=SettingsTheme.Make(themeId);
            r["CrWindow"]=theme.Back; r["CrPanel"]=theme.Panel; r["CrLine"]=theme.Line;
            r["CrText"]=theme.Text; r["CrMuted"]=theme.Muted; r["CrQuiet"]=theme.Quiet;
            r["CrAccent"]=theme.Accent; r["CrWarn"]=theme.Warn; r["CrActive"]=theme.ActiveBack; r["CrButton"]=theme.Button;
            Resources=r;
            Ref(this,BackgroundProperty,"Window");
            for(int i=0;i<ThemeIds.Length;i++) MarkTheme(themeButtons[i],themeId==ThemeIds[i]);
            ring.SetTheme(theme);
            UpdateNativeTheme();
        }

        static void MarkTheme(Button control,bool active)
        {
            Ref(control,BackgroundProperty,active?"Active":"Button"); Ref(control,BorderBrushProperty,active?"Accent":"Line");
            Ref(control,ForegroundProperty,active?"Accent":"Text");
            AutomationProperties.SetItemStatus(control,active?"Активная тема":"Доступная тема");
        }

        void Set(RingConfig config)
        {
            if(capturing || customArming) FinishCapture(null);
            binding=config.Hotkey;gestureBinding=config.GestureHotkey;
            (config.HoldToOpen?holdActivation:pressActivation).IsChecked=true;
            excludedPrograms=Rules.NormalizeExcludedPrograms(config.ExcludedPrograms);
            UpdateExclusions();
            generalSlots=config.Slots;
            generalCount=config.ActiveCount;
            profiles.Clear();
            profiles.AddRange((config.Profiles??Array.Empty<AppProfile>()).Select(p=>p.Copy()));
            editingProfile=-1;
            RefreshProfileChoice();
            LoadProfileDraft(generalSlots,generalCount);
            SetTheme(config.Theme);
            UpdateCapture();
            ShowError("");
        }

        void RefreshProfileChoice()
        {
            profileAssigning=true;
            try
            {
                profileChoice.ItemsSource=new[]{"Общий профиль"}.Concat(profiles.Select(p=>p.Program)).ToArray();
                profileChoice.SelectedIndex=editingProfile+1;
            }
            finally {profileAssigning=false;}
        }

        void LoadProfileDraft(Slot[] slots,int count)
        {
            sectors=slots.Select(s=>new SectorDraft(s)).ToArray();
            activeCount=count;selected=0;
            previews=sectors.Select(s=>s.AsSlot()).ToArray();
            SyncActiveCount();
            LoadEditor();
        }

        void SaveProfileDraft()
        {
            if(capturing || customArming)FinishCapture(null);
            ReadEditor();
            var slots=sectors.Select(s=>s.AsSlot()).ToArray();
            if(editingProfile<0){generalSlots=slots;generalCount=activeCount;}
            else {profiles[editingProfile].Slots=slots;profiles[editingProfile].Count=activeCount;}
        }

        void SwitchProfile(int index)
        {
            if(index==editingProfile || index< -1 || index>=profiles.Count)return;
            SaveProfileDraft();
            editingProfile=index;
            LoadProfileDraft(index<0?generalSlots:profiles[index].Slots,index<0?generalCount:profiles[index].Count);
            ShowError("");
        }

        void EditProfiles()
        {
            SaveProfileDraft();
            string keep=editingProfile<0?null:profiles[editingProfile].Program;
            var picker=new ExclusionsWindow(themeId,profiles.Select(p=>p.Program).ToArray(),profileMode:true){Owner=this};
            if(picker.ShowDialog()!=true)return;
            var names=picker.SelectedPrograms;
            if(profiles.Any(p=>!names.Contains(p.Program,StringComparer.OrdinalIgnoreCase)) &&
                MessageBox.Show(this,"Удалённые профили потеряют свои отдельные команды после сохранения. Продолжить?",
                    "Удаление профилей",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            ApplyProfilePrograms(names,keep);
        }

        void ApplyProfilePrograms(string[] names,string keep)
        {
            string newest=names.LastOrDefault(n=>!profiles.Any(p=>string.Equals(p.Program,n,StringComparison.OrdinalIgnoreCase)));
            var next=names.Select(n=>profiles.FirstOrDefault(p=>string.Equals(p.Program,n,StringComparison.OrdinalIgnoreCase))??
                new AppProfile{Program=n,Count=generalCount,Slots=generalSlots}.Copy()).ToArray();
            profiles.Clear();profiles.AddRange(next);
            editingProfile=profiles.FindIndex(p=>string.Equals(p.Program,keep,StringComparison.OrdinalIgnoreCase));
            if(newest!=null)editingProfile=profiles.FindIndex(p=>string.Equals(p.Program,newest,StringComparison.OrdinalIgnoreCase));
            RefreshProfileChoice();
            LoadProfileDraft(editingProfile<0?generalSlots:profiles[editingProfile].Slots,
                editingProfile<0?generalCount:profiles[editingProfile].Count);
        }

        void ResetCommands()
        {
            if(capturing || customArming)FinishCapture(null);
            var defaults=RingConfig.Defaults();
            if(editingProfile<0)
            {
                var retained=profiles.Select(p=>p.Copy()).ToArray();
                defaults.Profiles=retained;
                Set(defaults);
            }
            else
            {
                LoadProfileDraft(defaults.Slots,defaults.ActiveCount);
                ShowError("");
            }
        }

        void UpdateExclusions()
        {
            excludedHint.Text=excludedPrograms.Length==0 ? "Нет исключений. Кольцо доступно во всех приложениях." :
                "Кольцо не открывается в выбранных приложениях: "+excludedPrograms.Length+".";
        }

        void EditExclusions()
        {
            if(capturing || customArming)FinishCapture(null);
            var editor=new ExclusionsWindow(themeId,excludedPrograms) {Owner=this};
            if(editor.ShowDialog()!=true)return;
            excludedPrograms=Rules.NormalizeExcludedPrograms(editor.SelectedPrograms);
            UpdateExclusions();
        }

        void SyncActiveCount()
        {
            assigning=true;
            try {sectorCount.SelectedItem=activeCount;}
            finally {assigning=false;}
            ring.UpdateSlots(previews,activeCount);
            ring.SetSelected(selected);
            UpdateSectionHints();
            AutomationProperties.SetName(ring,"Выбор сектора кольца. Активных: "+activeCount+
                ". Стрелки или цифры до девяти выбирают сектор для редактирования.");
        }

        void ChangeActiveCount(int count)
        {
            if(count<RingConfig.MinActiveSlots || count>RingConfig.MaxActiveSlots || count==activeCount)return;
            if(capturing || customArming)FinishCapture(null);
            ReadEditor();
            activeCount=count;
            selected=Math.Min(selected,activeCount-1);
            SyncActiveCount();
            LoadEditor();
        }

        void SelectSector(int index)
        {
            if(index<0 || index>=activeCount || index==selected)return;
            if(capturing || customArming) FinishCapture(null);
            ReadEditor();
            selected=index;
            ring.SetSelected(index);
            LoadEditor();
        }

        void ReadEditor()
        {
            var current=sectors[selected];
            current.Label=name.Text;
            if(current.Kind=="app")current.App=value.Text;
            if(current.Kind=="url")current.Url=value.Text;
            if(current.Kind=="key" && key.SelectedItem is string keys && keys!=CustomAction)current.Key=keys;
        }

        void EditorChanged()
        {
            if(assigning)return;
            ReadEditor();
            RefreshPreview();
        }

        void RefreshPreview()
        {
            previews[selected]=sectors[selected].AsSlot();
            ring.UpdateSlots(previews,activeCount);
        }

        void LoadEditor()
        {
            assigning=true;
            var s=sectors[selected];
            try
            {
                selectedTag.Text="СЕКТОР "+(selected+1).ToString("00");
                name.Text=s.Label; kind.SelectedIndex=Array.IndexOf(Kinds,s.Kind); key.SelectedItem=Rules.Keys.ContainsKey(s.Key)?s.Key:CustomAction;
                value.Text=s.Kind=="app"?s.App:s.Kind=="url"?s.Url:"";
                value.Visibility=s.Kind=="app" || s.Kind=="url"?Visibility.Visible:Visibility.Collapsed;
                key.Visibility=s.Kind=="key"?Visibility.Visible:Visibility.Collapsed;
                browse.Visibility=s.Kind=="app"?Visibility.Visible:Visibility.Collapsed;
                bool registeredApp=s.Kind==InstalledApps.Kind;
                startAppDock.Visibility=registeredApp?Visibility.Visible:Visibility.Collapsed;
                startAppName.Text=string.IsNullOrEmpty(s.StartName)?"Не выбрано":s.StartName;
                startAppName.ToolTip=string.IsNullOrEmpty(s.StartName)?null:s.StartName;
                AutomationProperties.SetName(chooseStartApp,"Выбрать приложение из меню «Пуск». Сейчас: "+startAppName.Text);
                valueGroup.Visibility=s.Kind=="off"?Visibility.Collapsed:Visibility.Visible;
                valueLabel.Text=registeredApp?"Установленное приложение":s.Kind=="app"?"Локальная программа":s.Kind=="url"?"HTTPS-адрес":"Сочетание клавиш";
                editorHint.Text=registeredApp?"Приложение откроется при выборе сектора. Путь к .exe не нужен.":
                    s.Kind=="app"?"Выбирайте файл .exe без дополнительных аргументов.":
                    s.Kind=="url"?"Ссылка откроется в системном браузере только по вашему нажатию.":
                    s.Kind=="key"?"Команда отправится в окно, из которого открыли кольцо.":
                    "Этот сектор останется видимым в кольце, но не будет выполнять команду.";
                AutomationProperties.SetHelpText(value,valueLabel.Text);
            }
            finally {assigning=false;}
            UpdateActionCapture();
        }

        void Browse()
        {
            var picker=new Microsoft.Win32.OpenFileDialog
            {Filter="Программы (*.exe)|*.exe",CheckFileExists=true,Multiselect=false,Title="Выберите локальную программу"};
            if(picker.ShowDialog(this)==true)value.Text=picker.FileName;
        }

        void ChooseStartApp()
        {
            if(sectors[selected].Kind!=InstalledApps.Kind)return;
            var picker=new InstalledAppsWindow(themeId,sectors[selected].StartId) {Owner=this};
            if(picker.ShowDialog()==true) ApplyStartApp(picker.Selected);
            chooseStartApp.Focus();
        }

        bool ApplyStartApp(InstalledApp app)
        {
            var s=sectors[selected];
            if(s.Kind!=InstalledApps.Kind || app==null || !InstalledApps.IsId(app.Id) || !InstalledApps.IsName(app.Name))return false;
            ReadEditor();
            if(string.IsNullOrWhiteSpace(s.Label) || s.Label=="Сектор "+(selected+1) ||
                (!string.IsNullOrEmpty(s.StartName) && s.Label==SectorTitle(s.StartName)))
                s.Label=SectorTitle(app.Name);
            s.StartId=app.Id;s.StartName=app.Name;
            LoadEditor();
            RefreshPreview();
            ShowError("");
            return true;
        }

        static string SectorTitle(string text)
        {
            int length=Math.Min(18,text.Length);
            if(length<text.Length && char.IsHighSurrogate(text[length-1]))length--;
            return text.Substring(0,length).TrimEnd();
        }

        sealed class SectorDraft
        {
            internal string Label,Kind,App="",Url="",Key="Ctrl+C",StartId="",StartName="";
            internal SectorDraft(Slot s)
            {
                Label=s.Label; Kind=s.Kind;
                if(Kind=="app")App=s.Value;
                if(Kind=="url")Url=s.Value;
                if(Kind=="key")Key=s.Value;
                if(Kind==InstalledApps.Kind){StartId=s.Value;StartName=s.TargetName;}
            }
            internal Slot AsSlot()=>new Slot(Label.Trim(),Kind,Kind=="app"?App.Trim():Kind=="url"?Url.Trim():
                Kind=="key"?Key:Kind==InstalledApps.Kind?StartId:"")
                {TargetName=Kind==InstalledApps.Kind?StartName:null};
        }

        Button RecordingButton=>actionRecording?actionCaptureButton:gestureRecording?gestureCaptureButton:captureButton;
        bool CaptureHasFocus => RecordingButton.IsKeyboardFocusWithin
#if VALIDATE
            || testRoutedInput
#endif
            ;

        void ArmCapture()
        {
            if(capturing || (!captureButton.IsKeyboardFocusWithin && !captureButton.Focus()
#if VALIDATE
                && !testRoutedInput
#endif
                ))return;
            BeginCapture();
        }

        void ArmGestureCapture()
        {
            if(capturing || (!gestureCaptureButton.IsKeyboardFocusWithin && !gestureCaptureButton.Focus()
#if VALIDATE
                && !testRoutedInput
#endif
                ))return;
            BeginCapture(gesture:true);
        }

        void UpdateGestureCapture()
        {
            bool bound=!string.IsNullOrEmpty(gestureBinding);
            gestureText.Text=gestureRecording?"Нажмите кнопку…":bound?gestureBinding:"Назначить";
            gestureHint.Text=gestureRecording?"Нажмите Mouse4, Mouse5 или колёсико. Esc отменит запись.":
                bound?"Отдельная кнопка мыши. Наведи на сектор и отпусти. Её обычный клик заменяется.":
                "Выключен. Можно назначить отдельную кнопку мыши, не меняя режим вызова.";
            Ref(gestureText,TextBlock.ForegroundProperty,gestureRecording?"Accent":"Text");
            Ref(gestureHint,TextBlock.ForegroundProperty,gestureRecording?"Accent":"Muted");
            Ref(gestureCaptureButton,BackgroundProperty,gestureRecording?"Active":"Button");
            Ref(gestureCaptureButton,BorderBrushProperty,gestureRecording?"Accent":"Line");
            gestureOffButton.Visibility=bound && !gestureRecording?Visibility.Visible:Visibility.Collapsed;
            AutomationProperties.SetName(gestureCaptureButton,gestureRecording?"Запись кнопки жеста. Esc отменяет.":
                bound?"Изменить кнопку жеста: "+gestureBinding:"Назначить кнопку жеста удержания");
        }

        static bool SameMouse(string text,Trigger value)=>
            value.IsMouse && Trigger.Parse(text,out var other) && other.IsMouse &&
            value.Mouse==other.Mouse && value.Mods==other.Mods;


        void BeginCapture(bool action=false,bool gesture=false)
        {
            actionRecording=action;gestureRecording=gesture;
            customArming=false;
            capturing=true;
            awaitingRelease=Key.None;
            ShowError("");
            UpdateCapture();
        }

        void FinishCapture(string next)
        {
            bool action=actionRecording || customArming, wasGesture=gestureRecording;
            capturing=false;
            actionRecording=false;gestureRecording=false;
            customArming=false;
            if(action)
            {
                if(next!=null)sectors[selected].Key=next;
                LoadEditor();
                RefreshPreview();
            }
            else if(next!=null){if(wasGesture)gestureBinding=next;else binding=next;}
            UpdateCapture();
        }

        void UpdateCapture()
        {
            bool global=capturing && !actionRecording && !gestureRecording;
            hotkeyText.Text=global?"Нажмите комбинацию…":binding;
            Ref(hotkeyText,TextBlock.ForegroundProperty,global?"Accent":"Text");
            hotkeyHint.Text=global?RecordHint:ReadyHint;
            Ref(hotkeyHint,TextBlock.ForegroundProperty,global?"Accent":"Muted");
            Ref(captureStatus,Shape.FillProperty,global?"Accent":"Quiet");
            Ref(captureButton,BackgroundProperty,global?"Active":"Button");
            Ref(captureButton,BorderBrushProperty,global?"Accent":"Line");
            editCue.Visibility=global?Visibility.Collapsed:Visibility.Visible;
            saveButton.IsEnabled=!capturing && !customArming;
            AutomationProperties.SetName(captureButton,global?"Запись кнопки или комбинации, Esc отменяет":
                "Изменить кнопку вызова: "+binding);
            UpdateActionCapture();UpdateGestureCapture();
        }

        void UpdateActionCapture()
        {
            bool listening=actionRecording || customArming;
            bool custom=key.SelectedItem is string option && option==CustomAction;
            actionCaptureGroup.Visibility=key.Visibility==Visibility.Visible && (listening || custom)?Visibility.Visible:Visibility.Collapsed;
            actionCaptureText.Text=listening?"Нажмите комбинацию…":sectors[selected].Key+"   ·   Изменить";
            actionCaptureHint.Text=listening?"Только клавиатура. Esc отменит запись.":"Выполняется только при выборе сектора.";
            Ref(actionCaptureText,TextBlock.ForegroundProperty,listening?"Accent":"Text");
            Ref(actionCaptureHint,TextBlock.ForegroundProperty,listening?"Accent":"Quiet");
            Ref(actionCaptureButton,BackgroundProperty,listening?"Active":"Button");
            Ref(actionCaptureButton,BorderBrushProperty,listening?"Accent":"Line");
            AutomationProperties.SetName(actionCaptureButton,listening?"Запись комбинации для сектора. Esc отменяет":
                "Изменить комбинацию сектора: "+sectors[selected].Key);
        }

        void ArmActionCapture()
        {
            if(capturing || key.Visibility!=Visibility.Visible)return;
            customArming=true;
            UpdateCapture();
            if(actionCaptureButton.IsKeyboardFocusWithin || actionCaptureButton.Focus()
#if VALIDATE
                || testRoutedInput
#endif
                )BeginCapture(true);
            else FinishCapture(null);
        }

        void ActionChoiceChanged()
        {
            if(assigning)return;
            if(key.SelectedItem is string selectedKey && selectedKey==CustomAction)
            {
                customArming=true;
                UpdateCapture();
                key.IsDropDownOpen=false;
                int currentSector=selected;
                Dispatcher.BeginInvoke(new Action(()=>
                {
                    bool ownsWindow=IsActive;
#if VALIDATE
                    ownsWindow|=testRoutedInput;
#endif
                    if(customArming && selected==currentSector && ownsWindow &&
                       key.SelectedItem is string option && option==CustomAction) ArmActionCapture();
                    else if(customArming) FinishCapture(null);
                }),System.Windows.Threading.DispatcherPriority.Input);
            }
            else
            {
                EditorChanged();
                UpdateActionCapture();
            }
        }


        void ShowError(string message)
        {
            error.Text=message??"";
            error.Visibility=string.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
            footerHint.Visibility=string.IsNullOrEmpty(message)?Visibility.Visible:Visibility.Collapsed;
        }

        static Key ActualKey(KeyEventArgs e)=>e.Key==Key.System?e.SystemKey:e.Key==Key.ImeProcessed?e.ImeProcessedKey:e.Key;
        static uint Modifiers(ModifierKeys keys)=>(uint)keys & 15u;

        void OnCaptureKey(object sender,KeyEventArgs e)
        {
            Key key=ActualKey(e);
            if(awaitingRelease!=Key.None && key==awaitingRelease){e.Handled=true;return;}
            if(key==Key.Escape)
            {
                e.Handled=true;
                if(capturing || customArming){FinishCapture(null);awaitingRelease=key;}
                else if(kind.IsDropDownOpen || this.key.IsDropDownOpen)
                {kind.IsDropDownOpen=false;this.key.IsDropDownOpen=false;}
                else Close();
                return;
            }
            if(!capturing || !CaptureHasFocus || key==Key.Tab)return;
            e.Handled=true;
            if(e.IsRepeat || key==Key.LeftCtrl || key==Key.RightCtrl || key==Key.LeftAlt || key==Key.RightAlt ||
               key==Key.LeftShift || key==Key.RightShift || key==Key.LWin || key==Key.RWin)return;
            if(TryKeyboard(Modifiers(Keyboard.Modifiers),(uint)KeyInterop.VirtualKeyFromKey(key))) awaitingRelease=key;
        }

        bool TryKeyboard(uint mods,uint vk)
        {
            if(gestureRecording){gestureHint.Text="Для жеста нажмите кнопку мыши. Esc отменит запись.";return false;}
            if(actionRecording)
            {
                if(!ActionShortcut.TryFromKeyboard(mods,vk,out var action))
                {actionCaptureHint.Text="Выберите разрешённое сочетание клавиш. Esc отменит запись.";return false;}
                if(Trigger.Parse(binding,out var draftTrigger) && action.Conflicts(draftTrigger))
                {actionCaptureHint.Text="Эта комбинация уже открывает кольцо.";return false;}
                FinishCapture(action.Display);
                return true;
            }
            if(!Trigger.TryFromKeyboard(mods,vk,out var parsed))
            {
                hotkeyHint.Text="Эта комбинация недоступна. Попробуйте другую или нажмите Esc.";
                return false;
            }
            CompleteBinding(parsed);
            return true;
        }

        void OnCaptureMouse(object sender,MouseButtonEventArgs e)
        {
            if(!capturing || !CaptureHasFocus || e.ChangedButton==MouseButton.Left)return; // A click elsewhere changes focus and cancels.
            PointerButton mouse=e.ChangedButton==MouseButton.Middle?PointerButton.Middle:
                e.ChangedButton==MouseButton.XButton1?PointerButton.X1:
                e.ChangedButton==MouseButton.XButton2?PointerButton.X2:PointerButton.Right;
            e.Handled=true;
            if(actionRecording) actionCaptureHint.Text="Для команды используйте только клавиатуру.";
            else TryMouse(Modifiers(Keyboard.Modifiers),mouse);
        }

        bool TryMouse(uint mods,PointerButton mouse)
        {
            if(gestureRecording)
            {
                if(!Trigger.TryFromMouse(mods,mouse,out var gesture))
                {gestureHint.Text="Выберите боковую кнопку или колёсико.";return false;}
                if(SameMouse(binding,gesture))
                {gestureHint.Text="Это уже кнопка вызова. Для жеста выбери другое сочетание.";return false;}
                FinishCapture(gesture.Display);
                return true;
            }
            if(!Trigger.TryFromMouse(mods,mouse,out var parsed))
            {
                hotkeyHint.Text=mouse==PointerButton.Middle?"Эта кнопка недоступна с таким сочетанием.":
                    "Левая и правая кнопки не назначаются.";
                return false;
            }
            if(SameMouse(gestureBinding,parsed))
            {hotkeyHint.Text="Это сочетание уже назначено жесту удержания.";return false;}
            CompleteBinding(parsed);
            return true;
        }

        void CompleteBinding(Trigger parsed)
        {
            FinishCapture(parsed.Display);
            if(parsed.RequiresPlainMouseConfirmation && parsed.Display!=originalBinding)
            {
                Ref(hotkeyHint,TextBlock.ForegroundProperty,"Warn");
                hotkeyHint.Text="Кольцо заменит обычный средний клик. Прокрутка колёсиком не изменится.";
            }
            if(parsed.RequiresPlainKeyConfirmation && parsed.Display!=originalBinding)
            {
                Ref(hotkeyHint,TextBlock.ForegroundProperty,"Warn");
                hotkeyHint.Text="Одиночная буква или цифра перестанет печататься в других окнах, пока кольцо запущено.";
            }
        }

        internal void AcceptRegisteredTrigger(string existing)
        {
            // Keep the OS registration intact: WM_HOTKEY can take precedence over WPF KeyDown.
            if(!capturing || !IsActive || !CaptureHasFocus || !Trigger.Parse(existing,out var parsed) || parsed.IsMouse)return;
            if(actionRecording || gestureRecording)TryKeyboard(parsed.Mods,parsed.Key); else CompleteBinding(parsed);
        }

        void TrySave()
        {
            if(capturing || customArming)return;
            if(Trigger.Parse(binding,out var parsed) && parsed.RequiresPlainKeyConfirmation && binding!=originalBinding &&
                MessageBox.Show(this,"Windows будет отдавать эту клавишу кольцу вместо печати в других окнах. Назначить всё равно?",
                    "Одиночная клавиша "+binding,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            if(parsed.RequiresPlainMouseConfirmation && binding!=originalBinding &&
                MessageBox.Show(this,"Нажатие колёсика будет открывать кольцо вместо обычного среднего клика. Прокрутка колёсиком не изменится. Назначить всё равно?",
                    "Средняя кнопка мыши",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            if(gestureBinding!=originalGestureBinding && Trigger.Parse(gestureBinding,out var hold) &&
                hold.RequiresPlainMouseConfirmation &&
                MessageBox.Show(this,"Жест заменит обычное нажатие колёсика, даже короткое. Прокрутка не изменится. Назначить всё равно?",
                    "Жест на колёсике",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            SaveProfileDraft();
            var candidate=new RingConfig {Hotkey=binding,HoldToOpen=holdActivation.IsChecked==true,GestureHotkey=gestureBinding,Theme=themeId,
                ActiveCount=generalCount,Slots=generalSlots,Appearance=appearance.Copy(),
                DisableUpdateCheck=startupUpdate.IsChecked!=true,AutoUpdate=automaticUpdate.IsChecked==true,
                ExcludedPrograms=excludedPrograms.ToArray(),Profiles=profiles.Count==0?null:profiles.Select(p=>p.Copy()).ToArray()};
            var message=save(candidate);
            if(message==null) Close(); else ShowError(message);
        }

#if VALIDATE
        // QA supplies logical focus without activating a window or injecting input into the user desktop.
        bool testRoutedInput;
        internal void TestClickCapture()
        {
            testRoutedInput=true;
            captureButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,captureButton));
        }
        internal bool TestRouteKey(PresentationSource source,Key key,bool down)
        {
            var args=new KeyEventArgs(Keyboard.PrimaryDevice,source,Environment.TickCount,key)
                {RoutedEvent=down?Keyboard.PreviewKeyDownEvent:Keyboard.PreviewKeyUpEvent};
            RecordingButton.RaiseEvent(args);
            return args.Handled;
        }
        internal bool TestRouteMouse(MouseButton button)
        {
            var args=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,button)
                {RoutedEvent=Mouse.PreviewMouseDownEvent};
            RecordingButton.RaiseEvent(args);
            return args.Handled;
        }
        internal void TestClickGesture()
        {
            testRoutedInput=true;
            gestureCaptureButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,gestureCaptureButton));
        }
        internal string TestGesture=>gestureBinding;
        internal string TestGestureCue=>gestureHint.Text;
        internal bool TestGestureListening=>capturing && gestureRecording;
        internal void TestClearGesture()=>gestureOffButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,gestureOffButton));
        internal void TestArmAction(){testRoutedInput=true;BeginCapture(true);}
        internal void TestChooseCustom(){testRoutedInput=true;key.SelectedItem=CustomAction;}
        internal bool TestActionKey(uint mods,uint vk)=>actionRecording && TryKeyboard(mods,vk);
        internal bool TestActionListening=>capturing && actionRecording;
        internal string TestAction=>sectors[selected].Key;
        internal string TestActionMessage=>actionCaptureHint.Text;
        internal void TestArm()=>BeginCapture();
        internal void TestCancel()=>FinishCapture(null);
        internal bool TestKey(uint mods,uint vk)=>capturing && TryKeyboard(mods,vk);
        internal bool TestMouse(uint mods,PointerButton mouse)=>capturing && TryMouse(mods,mouse);
        internal string TestBinding=>binding;
        internal void TestTheme(string id)=>SetTheme(id);
        internal string TestCurrentTheme=>themeId;
        internal void TestSector(int value)=>SelectSector(value);
        internal int TestSelectedIndex=>selected;
        internal int TestActiveCount=>activeCount;
        internal void TestSetCount(int count)=>sectorCount.SelectedItem=count;
        internal void TestSwitchProfile(int index)=>profileChoice.SelectedIndex=index+1;
        internal void TestProfilePrograms(params string[] programs)
        {
            SaveProfileDraft();
            ApplyProfilePrograms(programs,editingProfile<0?null:profiles[editingProfile].Program);
        }
        internal bool TestIsUpdates=>showingUpdates && updateCard.Visibility==Visibility.Visible &&
            profileCard.Visibility==Visibility.Collapsed && columns.Visibility==Visibility.Collapsed && shortcutCard.Visibility==Visibility.Collapsed;
        internal void TestUpdatesTab()=>updatesTab.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,updatesTab));
        internal CheckBox TestStartupUpdate=>startupUpdate;
        internal CheckBox TestAutomaticUpdate=>automaticUpdate;
        internal void TestSave()=>TrySave();
        internal RadioButton TestActivationChoice(bool hold)=>hold?holdActivation:pressActivation;
        internal string TestActivationHint=>activationHint.Text;
        internal void TestResetCommands()=>resetCommandsButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,resetCommandsButton));
        internal void TestAppearanceTab(bool value)=>(value?appearanceTab:commandsTab).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,value?appearanceTab:commandsTab));
        internal bool TestIsAppearance=>showingAppearance&&appearanceEditorCard.Visibility==Visibility.Visible;
        internal RingSurface TestSharedPreview=>ring;
        internal double TestPreviewDiameter=>previewBox.Width;
        internal RingAppearance TestAppearanceDraft=>appearance.Copy();
        internal string TestAppearanceLabel(int i)=>appearanceNumbers[i].Text;
        internal Slider TestAppearanceSlider(int i)=>appearanceSliders[i];
        internal double TestAvailablePreviewWidth=>previewStage.ActualWidth;
        internal ScrollViewer TestAppearanceScroll=>settingsScroll;
        internal void TestResetAppearance()=>resetAppearanceButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,resetAppearanceButton));
        internal void TestSetExcludedPrograms(params string[] programs)
        {
            excludedPrograms=Rules.NormalizeExcludedPrograms(programs);UpdateExclusions();
        }
        internal string[] TestExcludedPrograms()=>excludedPrograms.ToArray();
        internal void TestKind(int index)=>kind.SelectedIndex=index;
        internal bool TestApplyStartApp(InstalledApp app)=>ApplyStartApp(app);
        internal string TestStartAppName=>startAppName.Text;
        internal void TestClickSector(int index)
        {
            var point=RingSurface.Polar(RingSurface.SectorAngle(index,activeCount),110);
            ring.TestClick(point,point);
        }
        internal bool TestRouteRingKey(PresentationSource source,Key choice)
        {
            var args=new KeyEventArgs(Keyboard.PrimaryDevice,source,Environment.TickCount,choice){RoutedEvent=Keyboard.KeyDownEvent};
            ring.RaiseEvent(args);return args.Handled;
        }
        internal string TestName {get=>name.Text;set=>name.Text=value;}
        internal string TestValue {get=>value.Text;set=>this.value.Text=value;}
        internal bool TestCapturing=>capturing;
#endif

    }
}
