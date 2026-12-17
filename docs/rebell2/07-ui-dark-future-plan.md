# ReBELL 2 — UI «Dark Future» (ReBECCA Purple): что менять и план

Статус: план (аудит — в `06-ui-audit.md`)
Палитра: тёмно-серый/чёрный (основа) + Rebecca Purple `#663399` (акцент), оттенки.
Дополнительно: полосы (штриховка) и прозрачность там, где нужно.

---

## 1. Визуальная система

### 1.1. Токены цвета

| Токен | Hex | Где |
|---|---|---|
| Void | `#07070A` | самый глубокий фон (лобби-подложка, фон экранов) |
| Base | `#0E0E12` | окна, панели (непрозрачные) |
| Surface | `#15151B` | поля ввода, строки списков, тултипы |
| Raised | `#1D1D25` | кнопки, вкладки, поднятые элементы |
| Stroke | `#2A2A35` | рамки, разделители |
| StrokeHot | `#4A2A6B` | активная/выбранная рамка (тёмный фиолетовый) |
| Disabled | `#3A3A46` | выключенные элементы |
| Text | `#E9E9F2` | основной текст |
| TextDim | `#A8A8B8` | второстепенный текст |
| TextMuted | `#6F6F82` | подсказки, неактивное |
| Purple | `#663399` | акцент, заливки, индикаторы, полосы |
| PurpleHover | `#8A5FBF` | hover |
| PurplePressed | `#4A2473` | нажатие |
| PurpleDeep | `#2E1547` | глубокие акцентные фоны |
| PurpleGlow | `#B58CE6` | фиолетовый **текст/иконки** (для контраста) |
| OnPurple | `#F4EEFF` | текст поверх фиолетовой заливки |

Семантика (функциональное исключение из двух цветов):
Positive `#4E8A5C`, Negative `#A43B45`, Warning `#B07A3A` — приглушённые,
только для здоровья/тревог/статусов. Всё остальное — строго 2 цвета.

### 1.2. Контраст (важно)

- `#663399` на `#0E0E12` даёт ≈ 2.3:1 — **нельзя** использовать как цвет мелкого
  текста. Только: заливки, индикаторы, рамки, полосы, крупные элементы.
- Для фиолетового текста/иконок на тёмном — `PurpleGlow #B58CE6` (≈ 7:1).
- Белый текст на заливке `#663399` — ≈ 8.4:1 (кнопки/активные вкладки — ок).
- Основной текст на Base — > 14:1, TextDim — > 6:1.
- Минимальная цель: 4.5:1 для текста, 3:1 для крупных иконок/границ.

### 1.3. Прозрачность

| Элемент | Alpha | Комментарий |
|---|---|---|
| Окна/панели | 92–96% | почти непрозрачные, читаемость важнее |
| Чат | ~86% | `#0B0B10` с alpha, чтобы видеть игру |
| HUD-подложки (тулбар, хотбар, алерты) | 78–85% | не перекрывать обзор |
| Тултипы | 90% | |
| Оверлеи/декор (полосы, виньетка, сканлайны) | 15–30% | |

### 1.4. Форма, полосы, движение

- Углы: 0–2 px, никаких «нанотрейзеновских» скруглений и глянцевых бевелов.
- Рамки: 1 px `Stroke`; выбранное/активное — 1–2 px `Purple`/`StrokeHot`.
- Скошенные углы 45° (6–8 px) для заголовков окон, активных вкладок и выбранных строк —
  через 9-slice текстуры или кастомный контрол.
- **Полосы**:
  - диагональная штриховка 45°: 2 px `#663399` с alpha 0.15–0.25, шаг 6–8 px;
  - тёмная штриховка (для неактивных зон) — `#1D1D25`/`#2A2A35`;
  - где: шапки окон, верхняя полоса лобби, активные вкладки, выбранная строка контекстного
    меню, полоса под верхним тулбаром, индикаторы тревог;
  - узкие вертикальные полосы слева у выбранных пунктов (2–3 px, Purple).
- Движение: без плавных CSS-переходов (их нет) — мгновенная смена состояний; опционально
  мягкая пульсация активных/тревожных элементов (2–4 Гц), лёгкие сканлайны только в
  лобби и полноэкранных меню, **не** в чате и HUD.

---

## 2. Что именно менять

### 2.1. Глобальная тема (даёт ~80% результата)

| Файл | Что | Маркер |
|---|---|---|
| новый `Content.Client/Backmen/ReBELL/UI/ReBELLPalettes.cs` | явные `ColorPalette` для Base/Surface/Purple/Positive/Negative | — (Backmen) |
| `Content.Client/Stylesheets/Stylesheets/NanotrasenStylesheet.Palettes.cs` | Primary/Secondary/Positive/Negative/Highlight → новые палитры | `ui-rebell-palettes` |
| `Content.Client/Stylesheets/CommonStylesheet.cs` | пути текстур кнопок/окон/чекбоксов/слайдеров/переключателей → `_Backmen/ReBELL/UI/*` | `ui-rebell-textures` |
| `Content.Client/Stylesheets/Stylesheets/NanotrasenStylesheet.cs` | (опционально) размеры шрифтов, цвет логотипа NT | `ui-rebell-*` |
| `Content.Client/Stylesheets/Sheetlets/ButtonSheetlet.cs` | проверить, что hover/pressed читаются; при необходимости — плоские `StyleBoxFlat` | `ui-rebell-*` |
| `Content.Client/Stylesheets/Sheetlets/PanelSheetlet.cs` | хардкод `#25252A` (`BackgroundDark`) → токен | `ui-rebell-*` |
| `Content.Client/Stylesheets/NTSheetlets/ContextMenuSheetlet.cs` | хардкод `ContextButtonPalette` (#000000/DarkSlateGray/LightSlateGray) → тёмный + PurpleHover/PurplePressed | `ui-rebell-context-menu` |
| `Content.Client/Stylesheets/Stylesheets/NanotrasenStylesheet.cs` (логотип) | `ntlogo` modulate → TextDim/PurpleGlow | `ui-rebell-logo` |

Палитра в `ColorPalette` задаётся полями `Element/HoveredElement/PressedElement/DisabledElement`,
`Background/BackgroundLight/BackgroundDark`, `Text/TextDark` — можно задать вручную
(не через `FromHexBase`), чтобы точно попасть в токены.

Рекомендуемое соответствие ролей:

- **Primary** — тёмная база: элемент `#1D1D25`, background `#0E0E12`, text `#E9E9F2`.
- **Secondary** — вариант базы для панелей/списков: `#15151B` / `#121218`.
- **Highlight** — Purple: `Base #663399`, hover `#8A5FBF`, pressed `#4A2473`,
  background `#241238`/`#1A0D2A`, text `#C9A8F0` (не `#663399`, см. контраст).
- **Positive/Negative** — приглушённые зелёный/красный (см. 1.1).

### 2.2. Текстуры (новый набор, upstream не трогаем)

Каталог: `Resources/Textures/_Backmen/ReBELL/UI/`.

Нужны 9-slice версии (SVG-исходник + `.96dpi.png`/обычный PNG + `attributions.yml`):
- кнопки: `button`, `open_left`, `open_right`, `open_both`, `small`, `rounded`, `rounded_bordered`,
  `Monotone/*`;
- окна: `window_header` (с полосой и скошенным углом), `window_header_alert`,
  `window_background`, `window_background_bordered`, `transparent_window_background_bordered`;
- контролы: `checkbox_*`, `switchbutton_*`, `slider_*`, `tabcontainer_panel`, `lineedit`,
  `tooltip`, `whisper`, `placeholder`, `stripeback`, `nanoheading`, `geometric_panel_border`,
  `black_panel_dark_thin_border`, `Radial/*`;
- иконки верхнего тулбара: перекрашенные в монохром (белый/серый) SVG/PNG, чтобы
  `Modulate` давал Purple на hover; либо оставить как есть и красить только подписи.

Текстуры кнопок модулируются палитрой (`MakeButtonRules` в `ButtonSheetlet`), поэтому
новые кнопки можно сделать серыми/белыми и получить нужный цвет через палитру.

### 2.3. Лобби

`Content.Client/Lobby/UI/LobbyGui.xaml` (+ частично Backmen-контролы):

**Фон лобби (RSI-анимации) не трогаем.** `AnimatedBackgroundControl` остаётся как есть:
никаких оверлеев, шейдеров, `Modulate`/тинта, сканлайнов, замены RSI или правок
`Resources/Textures/Backmen/LobbyScreens/*.rsi` и `lobbyscreens.yml`. Причина: фон — это
цикличный показ кадров RSI через `Texture`/`_buffer`; любые наложения и обесцвечивание
испортят картинку и могут сломать анимацию.

Что можно менять в лобби — только элементы **поверх** фона (панели с alpha, кнопки,
заголовки, changelog): в `LobbyGui.xaml` `Background` идёт первым ребёнком, `MainContainer`
лежит поверх него. Тёмные полупрозрачные подложки под кнопками/панелями дают нужный
контраст, не затрагивая сам фон.
- `WhiteLobbyTextButton` / `WhiteUICommandButton` / `WhiteCommandButton`
  (`Content.Client/Backmen/UI/Buttons`, без маркеров): сейчас белый/жёлтый hover/зелёный
  pressed/красный toggle — заменить на Text / PurpleGlow / PurplePressed / Purple;
  добавить при hover вертикальную полосу слева или подчёркивание.
- `LobbyGui.xaml`: панель `LobbyBackground` → полупрозрачная Surface с 1 px Stroke;
  заголовок/верхняя зона — полосатая; changelog — `#0B0B10` 90% + полоса слева;
  `VoteContainer`/`RollerMenu` — без изменений.
- `LobbyCharacterPreviewPanel.xaml`, `HumanoidProfileEditor.xaml`, `CharacterSetupGui.xaml`,
  `CharacterPickerButton.xaml`, `LoadoutWindow` — палитра + выбранные строки/вкладки
  (Purple 20–30% + полоса слева), кнопки, поля ввода.
- `HumanoidProfileEditor.Roles.cs` — хардкод `#464966` → Surface/StrokeHot.

### 2.4. Верхний тулбар

`Content.Client/UserInterface/Systems/MenuBar/Widgets/GameTopMenuBar.xaml` +
`Content.Client/UserInterface/Controls/MenuButton.cs`:

- `MenuButton.cs`: хардкод `#5a5a5a/#646464/#464646` и красных `#640000/#960000` →
  TextDim / PurpleGlow / PurplePressed (красный оставить только для опасных действий,
  если он там используется).
- подложка: полупрозрачная тёмная полоса (78–85%) с нижней 1 px фиолетовой линией —
  через `PanelContainer`/`ReBELLStripeBack` в XAML (маркеры).
- иконки: перекрашенные монохромные + modulate; клавиши-подписи — TextMuted.
- hover: фон Raised, иконка PurpleGlow, рамка/полоса Purple; pressed — PurpleDeep.

### 2.5. Чат

- `Content.Client/UserInterface/Systems/Chat/Widgets/ChatBox.xaml`:
  панель `StyleNano.StyleClassChatPanel` → новая (или существующая `ChatInputBox.StyleClassChatPanel`)
  с фоном Surface 86% и рамкой Stroke; `OutputPanel` — без изменений.
- `Content.Client/Stylesheets/Sheetlets/ChatSheetlet.cs`: alpha и цвет фона, рамка ввода;
  кнопки каналов/фильтров — тёмные с Purple border.
- `ChatWindow.xaml` — FancyWindow с полосатой шапкой.
- `ChannelFilterPopup.xaml` — Surface + StrokeHot, активные строки — Purple.
- `ChannelFilterButton.cs` — `#4b4e66/#777ba6/#789B8C` → Raised/PurpleHover/PurplePressed.
- `ChatUIController.cs:286` — `#25252ADD` → `#0B0B10` alpha 0.86.
- `ChatChannelExtensions.cs` (shared) — цвета каналов: приглушить яркие (Orange/LimeGreen/
  LightSkyBlue/MediumPurple/HotPink) в тёмную палитру; Admin/Alert можно оставить красным.
  Правка shared-файла — маркер.
- `ChatGameScreenSheetlet` — проверить фон и всплывающие сообщения.

### 2.6. Контекстное меню (ПКМ)

`ContextMenuSheetlet` (см. 2.1) + при желании:
- `ContextMenuPopup.xaml` / `ContextMenuElement.xaml` — вертикальная Purple-полоса
  у выбранного пункта, скос/полоса в шапке (если появится шапка);
- шрифты глаголов: InteractionVerb BoldItalic, ActivationVerb Bold, AlternativeVerb Italic —
  оставить, но цвет Text / PurpleGlow для доступных, TextMuted для недоступных;
- `ExamineButtonSheetlet` — hover Purple;
- иконки `group.svg` — перекрасить в TextDim.
- Учесть: у `ContextMenuSheetlet` собственный `ContextButtonPalette`, палитра темы его
  **не** перекрашивает — править обязательно.

### 2.7. HUD

- `AlertsUI.xaml` — сетка алертов справа сверху: подложка/индикатор cooldown (в `AlertControl`),
  рамка Purple для активных, фон Surface 80%.
- `HotbarGui.xaml`, `InventoryGui.xaml`, `HandsContainer`, `ItemSlotButtonContainer`:
  слоты/карманы — тёмные панели, выбранный слот — Purple рамка/полоса; проверить
  `SlotButton`/`ItemSlotButton` текстуры (`Slots/*`) — либо новый набор, либо tint.
- `ActionsBar.xaml` + `ActionSheetlet` — кнопки действий: тёмные, hover Purple, cooldown-график
  фиолетовый; активные — PurpleDeep.
- `Targeting` (Backmen), `GhostGui`, `Vote`, `Roller` — палитра + прозрачность.
- `DefaultGameScreen.xaml` / `SeparatedChatGameScreen.xaml` — не менять раскладку без нужды;
  возможны отступы/прозрачность виджетов.

### 2.8. Окна и меню

- `WindowSheetlet`, `FancyWindow`, `Stripeback`, `TabContainerSheetlet`, `TooltipSheetlet`,
  `ItemStatusSheetlet`, `ActionSheetlet` — новые текстуры/палитра (см. 2.1–2.2).
- Escape/Options/Changelog/Admin/Bwoink/Guidebook/лоудауты — в основном палитра;
  точечно — хардкоды в XAML:
  `#25252A/#202023/#1B1B1E/#040404/#000000/#162031/#4972A1` и т.п. в
  `AirAlarmWindow`, `Atmos*`, `CargoConsoleMenu`, `FancyResearchConsole*`,
  `VesselRow`, `SupermatterEntryContainer`, `AdminNotesLinePopup`,
  `GasTankWindow` и др. — заменить на токены (XAML-маркеры `<!-- start-backmen: ... -->`).
- Прочее: `MenuBar` подсказки, тултипы, `RadialMenu`, `ProgressBar`, скроллбары —
  проверить на тёмной палитре, при необходимости новые текстуры.

### 2.9. Найденные хардкоды (сводно)

- `MenuButton.cs` — цвета верхнего тулбара.
- `ChannelFilterButton.cs` — чат-фильтры.
- `ChatUIController.cs:286` — фон чата.
- `ContextMenuSheetlet.cs` — палитра ПКМ.
- `StripeBack.cs` — `EdgeColor #525252`.
- `StorageWindow.cs`, `ItemGridPiece.cs`, `GasTankWindow.cs`, `MapGridControl.xaml.cs`,
  `HumanoidProfileEditor.Roles.cs` — точечные цвета.
- XAML-окна с `StyleBoxFlat BackgroundColor=...` (см. 2.8).

---

## 3. Технические правила

- Ничего не перезаписываем в `Resources/Textures/Interface/Nano/*` — новые текстуры
  только в Backmen-дереве.
- Новые контролы/палитры/оверлеи — в `Content.Client/Backmen/ReBELL/UI/...`.
- Правки upstream-файлов — только с маркерами:
  C# — `// start-backmen: ui-rebell-<tag>` … `// end-backmen: ui-rebell-<tag>`;
  XAML/XML — `<!-- start-backmen: ui-rebell-<tag> -->` … `<!-- end-backmen: ui-rebell-<tag> -->`;
  YAML — `# start-backmen: ...`.
- Старые `StyleNano`/`StyleSpace` не трогаем.
- Классы стилей с префиксом `ReBELL*`, чтобы не конфликтовать с upstream.
- Сборка: `dotnet build Content.Client -c Debug`, затем `Content.Server` при правках shared;
  проверка в клиенте: лобби → редактор → игра → тулбар → чат → ПКМ → окна.
- **Проверено:** фон лобби изолирован от темы — `AnimatedBackgroundControl` не имеет
  style-классов и не использует палитру; все текущие правила для `TextureRect` в шитах идут
  с классами (`CheckBox`, `OptionTriangle`, `NTLogo*`), а в `LobbyGui.xaml` фон — первый
  ребёнок, поверх него лежит `MainContainer`. Пока новые правила не нацелены на «голый»
  `TextureRect`, смена палитры и текстур кнопок/окон фон не затронет.

---

## 4. Этапы

| Этап | Содержание | Результат |
|---|---|---|
| 0 | Аудит (готово, `06-ui-audit.md`) | карта UI |
| 1 | Подготовка: `ReBELLPalettes`, токены, генерация текстур, стили-классы; палитра подключается, но текстуры ещё старые | фундамент, скриншоты «до» |
| 2 | Глобальный скин: палитра в `NanotrasenStylesheet`, хардкоды чата/тулбара/ПКМ, текстуры кнопок/окон | ~80% вида, все экраны уже в теме |
| 3 | Лобби: фон, кнопки, панели, changelog, редактор, превью | лобби в Dark Future |
| 4 | HUD: верхний тулбар, чат, алерты, хотбар, инвентарь, экшн-бар | игровой экран |
| 5 | Контекстное меню, окна, тултипы, вкладки, Escape/Options/Guidebook | вторичные экраны |
| 6 | Полировка: полосы, прозрачность, иконки, лёгкие анимации/сканлайны, скриншоты «после», проверка контраста | готовый скин |

### Критерии приёмки

- В теме нет цветов вне палитры, кроме семантических (health/alert) и лобби-фона.
- Текст читается: контраст ≥ 4.5:1; `#663399` не используется как мелкий текст.
- Прозрачность и полосы не мешают читать чат/меню (проверка на светлом и тёмном фоне).
- Все экраны открываются, бинды/кнопки работают, сборка зелёная.
- Скриншоты «до/после» по каждому этапу.

---

## 5. Что нужно решить перед стартом

1. **Семантические цвета** — оставляем приглушённые зелёный/красный для здоровья и тревог
   (рекомендую) или уводим всё в фиолетовый/серый?
2. **Насыщенность полос** — едва заметные (alpha 0.12–0.18) или выраженные (0.25–0.35)?
3. **Шрифт** — оставляем Noto Sans + Bedstead в лобби (рекомендую) или добавляем
   моноширинный для цифр/статусов?
4. **Объём первого прохода** — только палитра + текстуры (этап 2) или сразу
   лобби + тулбар + чат + ПКМ (этапы 2–4)?

*(Фон лобби — решено: RSI-анимации не трогаем, см. 2.3.)*

---

## 6. Статус реализации (первый проход)

- [x] Палитра Dark Future (`Content.Client/Backmen/ReBELL/UI/ReBELLPalettes.cs`) подключена к `NanotrasenStylesheet`.
- [x] `ButtonPalette` больше не подменяет pressed на зелёный — нажатие фиолетовое.
- [x] Новые текстуры в `Resources/Textures/_Backmen/ReBELL/UI/` и приоритетный рут темы (Nano — fallback):
      кнопки, окна, заголовки, lineedit, tooltip, чекбоксы, tabcontainer, stripeback, chat-фон, geometric border.
- [x] Полосатые заголовки окон (`WindowHeadingBackground` через `stripeback`).
- [x] Хардкоды: верхний тулбар (`MenuButton`), контекстное меню, фильтр чата, фон чата, `StripeBack`,
      цвета каналов чата, кнопки лобби, changelog-иконки, роли, research-консоль, storage-подсветка.
- [x] Панели лобби (changelog, server info, round time, chat) — тёмные полупрозрачные с фиолетовой рамкой.
- [x] Фон лобби (RSI-анимации) не тронут.
- [x] Проверено визуально: лобби, «Игровые настройки», «Настройки персонажа» (вкладки, чекбоксы, кнопки).
- [ ] Контекстное меню (ПКМ) — палитра обновлена, нужна визуальная проверка в игре.
- [ ] Полный обход окон (машины, админка, guidebook, bwoink, cargo, атмос) — палитра применяется,
      нужен проход по скриншотам и точечная замена оставшихся синих/светлых акцентов.
- [ ] Доп. акценты: подложка/полоса верхнего тулбара, hover-состояния, лёгкие анимации.

Скриншоты: [ui-darkfuture-lobby.png](ui-darkfuture-lobby.png), [ui-darkfuture-options.png](ui-darkfuture-options.png).
