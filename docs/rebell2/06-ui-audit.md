# ReBELL 2 — UI: инвентаризация и план обновления

Статус: аудит + предложение
Ветка: любая (UI-работы лучше выделить в отдельную)

---

## 1. Как устроен UI (точка входа)

Активная тема: **`NanotrasenStylesheet`** (`Content.Client/Stylesheets/Stylesheets/NanotrasenStylesheet.cs`).
`StylesheetManager` при инициализации ставит:

```csharp
_userInterfaceManager.Stylesheet = SheetNanotrasen;
```

Старые `StyleNano` / `StyleSpace` помечены `[Obsolete]` и оставлены для совместимости.

### Палитра (правится в одном месте)

`NanotrasenStylesheet.Palettes.cs`:

| Роль | Палитра | База |
|---|---|---|
| Primary | Navy | `#4f5376` |
| Secondary | Slate | `#545562` |
| Positive | Green | `#3c854a` |
| Negative | Red | `#b62124` |
| Highlight | Gold | `#a88b5e` |

Сами палитры — в `Content.Client/Stylesheets/Palette/Palettes.cs`
(`ColorPalette.FromHexBase`, с автогенерацией светлых/тёмных/ховер-вариантов).

### Шрифты

`NanotrasenStylesheet`: Noto Sans, базовый размер 12, small 10, large 14.

### Sheetlets (правила стилей)

`Content.Client/Stylesheets/Sheetlets`:

Button, Checkbox, ConfirmButton, Dividers, FancyTree, HLine, ItemList, Label, LineEdit,
ListContainer, MenuButton, MonotoneButton, MonotoneCheckBox, OptionButton, Panel, Placeholder,
ProgressBar, RadialMenu, Scrollbar, Slider, Stripeback, SwitchButton, TabContainer, Text, Window.

Отдельные HUD-шителеты (`NTSheetlets` и др.):
`ActionSheetlet`, `ChatGameScreenSheetlet`, `ChatSheetlet`, `ContextMenuSheetlet`,
`ExamineButtonSheetlet`, `ItemStatusSheetlet`, `TooltipSheetlet`, `NanoHeadingSheetlet`.

Текстуры темы: `Resources/Textures/Interface/Nano/*` (панели, кнопки, чекбоксы, рамки),
плюс `Resources/Textures/Interface/*` (Alerts, Actions, Inventory, ItemStatus, Emotes, ...).
Кастомные бэкменовские: `Resources/Textures/Backmen/Interface/*`.

---

## 2. Инвентаризация экранов и элементов

### 2.1. Лобби

`Content.Client/Lobby/UI/LobbyGui.xaml` (уже кастомный: `BackMen and Ataraxia Lobby`)

- `AnimatedBackgroundControl` — анимированный фон (Backmen: `Content.Client/Backmen/UI/AnimatedBackground`).
- `MainContainer` → `SplitContainer` → `LeftSide` → `DefaultState`.
- `TopLeft`: панель `LobbyBackground`, `PlaytimeComment`.
- `Center`: вертикальный стек кнопок:
  `ReadyButton`, `ObserveButton`, `CharacterSetupButton`, `OptionsButton`, `VotemenuButton`,
  `AHelpButton`, `ChangelogButton`, `QuitButton` — классы `WhiteLobbyTextButton` /
  `WhiteUICommandButton` (Backmen-кнопки, белый текст).
- `Changelog` — панель справа сверху (`MaxWidth=400`, тёмный фон `#000000C0`, скролл).
- `CharacterSetupState` — экран редактора персонажа.
- `LobbyCharacterPreviewPanel.xaml` — предпросмотр персонажа.
- `HumanoidProfileEditor.xaml` + части (`BasicInfo`, `Appearance`, `Markings`, `Traits`, `Roles`,
  `FlavorText`, `Exports`) + `HumanoidProfileEditorSheetlet` — редактор.
- `LoadoutWindow`, `LoadoutContainer`, `LoadoutGroupContainer`, `SubLoadoutContainer`.
- `ObserveWarningWindow`, `CharacterSetupGui`, `CharacterSetupGuiSavePanel`.

### 2.2. Верхний тулбар

`Content.Client/UserInterface/Systems/MenuBar/Widgets/GameTopMenuBar.xaml`

- Вертикальный `BoxContainer`, внутри два горизонтальных ряда `MenuButton`.
- Ряд 1: Escape, Emotes, Guidebook, Character, Crafting.
- Ряд 2: Actions, Admin, Language, Sandbox, AHelp, ... (кнопки с иконками SVG 192dpi).
- Каждая кнопка: `MinSize="96 32"`, `HorizontalExpand`, `AppendStyleClass` —
  `ButtonSquare` / `ButtonOpenRight`, `Icon` из `/Textures/Interface/*.svg.192dpi.png`.
- Привязки клавиш через `ContentKeyFunctions`/`EngineKeyFunctions`.

### 2.3. Чат

- `Content.Client/UserInterface/Systems/Chat/Widgets/ChatBox.xaml`:
  `PanelContainer (StyleNano.StyleClassChatPanel)` → `OutputPanel Contents` + `ChatInputBox`.
- `ChatWindow.xaml` — отдельное `FancyWindow` для вынесенного чата.
- `ChannelFilterPopup.xaml` — фильтр каналов.
- `ChatSheetlet` — фон `SecondaryPalette.Background` с alpha 221, прозрачные `LineEdit`,
  кнопки каналов/фильтров из `RoundedButtonBorderedPath`.
- Контроллеры: `ChatUIController` (каналы, фильтры, реплики, TTS-интеграция).

### 2.4. Контекстное меню (ПКМ)

- `ContextMenuPopup.xaml`: `PanelContainer MenuPanel` → `ScrollContainer`.
- `ContextMenuElement.xaml` — пункт меню (глагол).
- `ContextMenuSheetlet`: фон окна — `WindowBackgroundBorderedPath`, кнопки —
  белая текстура, цвета/ховеры захардкожены отдельно:
  - `ContextButtonPalette`: база `#000000`, hover `DarkSlateGray`, pressed `LightSlateGray`;
  - шрифты по типам: InteractionVerb — BoldItalic, ActivationVerb — Bold,
    AlternativeVerb — Italic, Verb — Regular (12);
  - иконки `group.svg` для раскрытия/подтверждения.
- `ExamineButtonSheetlet`, `VerbMenuElement`.

### 2.5. HUD

- **AlertsUI** (`.../Alerts/Widgets/AlertsUI.xaml`) — сетка алертов, правый верхний угол.
- **HotbarGui** (`.../Hotbar/Widgets/HotbarGui.xaml`) — нижняя панель: карманы/хранилища,
  руки, mech-hands, `HandsContainer`.
- **InventoryGui** (`.../Inventory/Widgets/InventoryGui.xaml`) — инвентарный хотбар,
  кнопка-переключатель `Slots/toggle`.
- **ActionsBar** (`.../Actions/Widgets/ActionsBar.xaml`) — горизонтальный бар действий
  (`ActionButtonContainer`, Rows=1) + окно `ActionsWindow`.
- **ChatBox** (см. выше), **GhostGui**, **Storage**, **CharacterWindow**,
  **Objectives**, **SandboxWindow**, **Stripeback** (шапки окон).

### 2.6. Окна и меню

- Escape-меню: `EscapeUIController`, `EscapeContextUIController`, `OptionsUIController`,
  `ChangelogUIController` (без XAML — собираются кодом).
- Options (вкладки настроек), Admin-панель, Bwoink, Guidebook, лобби-редактор, лоудауты.
- Общие окна: `FancyWindow`, `DefaultWindow`, `Stripeback`, попапы/тултипы.

### 2.7. Общие контролы

`Label`, `Button`, `MenuButton`, `LineEdit`, `OptionButton`, `Checkbox`, `Slider`,
`SwitchButton`, `ProgressBar`, `TabContainer`, `Scrollbar`, `Tooltip`, `RadialMenu`,
`FancyTree`, `ItemList`, `Window`, `Panel`, `Stripeback`.

---

## 3. Направление для ReBELL 2

Базовую вёрстку и UX не ломаем — делаем **скин** через палитру и шиты, точечно переопределяя
XAML там, где нужен новый порядок/структура.

### Вариант A. «Холодный индастриал» (рекомендую)

- Primary: графит/чернила (`#2a2d34`), Secondary: холодный slate (`#3b4450`);
- Highlight: ржавчина/кровь (`#9b3a2e`), Positive: тусклая зелень, Negative: тёмно-бордовый;
- акценты — приглушённый циан/сталь; меньше «нанотрейзеновского» синего;
- угловатые панели (меньше радиусов), тонкие 1px рамки, лёгкие внутренние тени;
- моноширинный шрифт для чисел/статусов (опционально), Noto Sans — для текста.

### Вариант B. «Ржавая станция»

- Тёплый тёмный металл, оранжево-ржавые акценты, потёртые текстуры, царапины;
- более «грязный» вид, меньше глянца.

### Вариант C. «Цифровой глюк» (сильнее отходит от канона)

- Чёрно-белая база + токсичный зелёный/маджента, сканлайны, глитч-ховеры;
- хорошо для экранов, но может утомлять в долгой игре.

### Общие принципы

- Контраст текста ≥ 4.5:1, проверить на тёмной теме и в лобби.
- Один источник цвета — `Palettes`/`NanotrasenStylesheet.Palettes`, без размазанных хардкодов.
- Изменения — в Backmen-дерево или отдельные sheetlets; правки upstream-файлов — с маркерами
  `// start-backmen: ui-rebell`.
- Не трогать логику/привязки клавиш — только визуал.

---

## 4. План по этапам

| Этап | Что | Файлы |
|---|---|---|
| 0 | Палитра и шрифты (глобально перекрашивает почти всё) | `Palettes.cs`, `NanotrasenStylesheet*.cs` |
| 1 | Лобби: фон, кнопки, changelog, превью, редактор | `LobbyGui.xaml`, `Backmen/UI/*`, `HumanoidProfileEditor*` |
| 2 | Верхний тулбар: иконки, фон, ховеры, возможно компактнее | `GameTopMenuBar.xaml` + `MenuButton` sheetlet |
| 3 | Чат: панель, ввод, каналы/фильтры, вывод | `ChatBox.xaml`, `ChatSheetlet`, `ChannelFilterPopup.xaml` |
| 4 | Контекстное меню: палитра, шрифты, иерархия, ховеры | `ContextMenuSheetlet`, `ContextMenuElement.xaml` |
| 5 | HUD-виджеты: алерты, хотбар, инвентарь, экшн-бар | `*Gui.xaml`, `AlertsUI`, `ActionsBar` |
| 6 | Окна: Escape, Options, Guidebook, Admin, Bwoink | `FancyWindow`/`Stripeback` sheetlets, контроллеры |
| 7 | «Специи»: лёгкие сканлайны/виньетка на UI, анимации | отдельные оверлеи/шейдеры, осторожно |

### Что сделать до правок

1. Выбрать направление (A/B/C или свой набор).
2. Зафиксировать 5–7 цветов палитры и 1–2 акцентных.
3. Собрать референс-скриншоты «до» для каждого этапа.
