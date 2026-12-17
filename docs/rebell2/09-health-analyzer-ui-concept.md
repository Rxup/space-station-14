# ReBELL 2 — Health Analyzer UI: разбор и новый концепт

Макеты:
- `ui-health-analyzer-concept.png` — обычный гуманоид;
- `ui-health-analyzer-arachne.png` — арахна.

---

## 1. Как устроен анализатор сейчас

### Клиент

| Файл | Роль |
|---|---|
| `Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml` | `FancyWindow` (~350 px): `ScrollContainer`, `SpriteView` (status-doll), `PartView` с 10 `TextureButton`, имя/вид, сетка показателей, алерты, `GroupsContainer`, `PainCausesDisplay` |
| `HealthAnalyzerWindow.xaml.cs` | `Populate(HealthAnalyzerScannedUserMessage)`, сборка damage-групп, алертов, статуса, отображение выбранной части |
| `HealthAnalyzerBoundUserInterface.cs` | открывает окно, шлёт `HealthAnalyzerPartMessage(Owner, TargetBodyPart?)` при выборе части |
| `HealthAnalyzerControl.xaml/.cs` | старый/отдельный контрол (в текущем UI не используется) |

Заголовок: `SpriteView` показывает `AlertSpriteView` — слой-долл с иконками состояния частей
(`GetWoundableStatesOnBody` → `TargetBodyPart` → `WoundableSeverity`). Сверху наложен
`PartView` (57×96) с кнопками частей; ниже — текстовые данные, алерты и список групп урона.

### Сервер

- `HealthAnalyzerSystem` собирает `HealthAnalyzerUiState` (температура, кровь, голод/жажда,
  состояние, алерты, `Body`, `Part`, `Damage`, `PainCauses`, `BoneAlerts` и т.д.).
- `OnHealthAnalyzerPartSelected` принимает `HealthAnalyzerPartMessage`:
  - `BodyPart == null` → сканировать всё тело;
  - иначе `SharedTargetingSystem.NormalizeTarget`, `_bodySystem.ConvertTargetBodyPart`,
    `TryGetWoundableTargetByType(...)` → `BeginAnalyzingEntity(analyzer, owner, partEntity)`.

---

## 2. Почему выбор конечности сломан

1. **Кнопки `PartView` невидимы.** В `HealthAnalyzerWindow.xaml` они имеют только
   `StyleClasses="TargetDollButtonHead"` и т.п. Таких style-классов в активной теме
   (`NanotrasenStylesheet`) и вообще в текущем коде **нет** — это остатки старой разметки.
   В отличие от `TargetingControl.xaml` (где у кнопок есть дочерние `TextureRect` с
   картинками `/Textures/Interface/Targeting/Doll/*.png`), у кнопок анализатора **нет ни
   текста, ни текстуры** — они просто не рисуются. В итоге `PartView` поверх `SpriteView`
   выглядит как просто долл, и «выбор конечности» отсутствует.

2. **Модель выбора ограничена гуманоидом.** `HealthAnalyzerPartMessage` передаёт только
   `TargetBodyPart`, а сервер конвертирует его через `ConvertTargetBodyPart` →
   `TryGetWoundableTargetByType` в стандартные категории (`Head`, `Torso`, `ArmLeft`...).
   У арахн:
   - `ArachneAbdomen`, `ArachneFront` и `SpiderLegLeft1..4` / `SpiderLegRight1..4` —
     отдельные органы; в `SurgeryBodyPartMapping` они сводятся к `Groin`/`Leg Left`/`Leg Right`,
     а стандартных органов `LegLeft`/`LegRight` у арахны нет;
   - следовательно, выбор ноги/брюшка/головогруди через анализатор невозможен в принципе;
   - `AlertSpriteView`/`GetWoundableStatesOnBody` тоже строит статусы только по
     `TargetBodyPart` (человеческий набор), поэтому сегменты арахны не отображаются и не
     подсвечиваются.

Итог: у людей кликнуть по конечности фактически нельзя из-за невидимого оверлея; у арахн
даже при видимом долле не выбираются уникальные органы. Плюс `PartView.Visible` привязан к
`SpriteView.Visible`, а `SetActiveButtons` — к наличию `TargetingComponent`.

---

## 3. Концепт: «Медицинский сканер» (в стиле хирургического терминала)

![Гуманоид](ui-health-analyzer-concept.png)

![Арахна](ui-health-analyzer-arachne.png)

Компоновка (широкое тёмное окно, две колонки):

### Левая колонка — «Карта тела»

- Тот же рисованный `BodyMapControl`, что и в новом Surgery UI:
  - гуманоидный силуэт (`target-doll`) **или** силуэт арахны (верхняя человеческая часть +
    паучье брюшко + 8 лап);
  - узлы — **органы** (не абстрактные `TargetBodyPart`): голова, торс, руки/кисти,
    ноги/стопы; у арахны — `ArachneFront`, `ArachneAbdomen`, `SpiderLegLeft1..4`,
    `SpiderLegRight1..4`;
  - цвет узла зависит от `WoundableSeverity`: здоровый — тёмно-фиолетовый, повреждённый —
    приглушённо-красный/янтарный, выбранный — пульсирующее светло-фиолетовое кольцо;
  - клик по узлу — выбор органа; «Назад»/клик по пустому месту — возврат ко всему телу;
  - под картой — строка «ВЫБРАНА: ЛЕВАЯ НОГА 2 / перелом».
- Под картой — **Тревоги** (алерты): чипы с цветной полосой и рамкой:
  кровотечение, нежизнеспособность, болезнь, травма органа, перелом/повреждение кости,
  голод/жажда, болевой иммунитет.

### Правая колонка

- **Карточка пациента**: имя, вид, статус (Alive / SoftCritical / Critical / Dead)
  крупным бейджем; индикатор режима сканирования (`СКАН: АКТИВЕН / НЕТ ДАННЫХ`).
  Можно оставить маленький портрет существа (реальный спрайт, а не status-doll).
- **Показатели** — не таблица, а ряд карточек-«плиток»:
  температура, кровь, голод, жажда; у каждой — подпись, значение и (где есть смысл)
  небольшая полоса/шкала. Общий урон — крупное число рядом с «ПОВРЕЖДЕНИЯ».
- **Повреждения** — карточки/полосы по группам урона:
  иконка группы, название, сумма, горизонтальная полоса; внутри — типы урона
  (как раскрытая строка под названием). Никакой двухколоночной таблицы.
- **Боль** — отдельная полоса с числом и, при наличии, список причин боли
  (существующий `PainCausesDisplay` перекрашивается/переносится сюда).
- **Тревоги** — в левой колонке или под показателями, в зависимости от ширины.

### Стиль

- Тёмная база, тонкие рамки, тёмно-фиолетовые акценты, сканлайны по карте тела.
- Заголовки — Bedstead, текст — Noto Sans, как в остальном обновлённом UI.
- Семантические цвета: красный — опасность (кровотечение, критические травмы),
  янтарный — предупреждения, зелёный — стабильность; всё приглушённое, в рамках палитры.

---

## 4. Что придётся поправить в коде

### Для нового UI

1. **Отдельный контрол карты тела для анализатора** или обобщение `BodyMapControl`:
   - текущий `BodyMapControl` (Surgery UI) рисует силуэт, узлы, Arachne-раскладку и уже
     поддерживает категории; нужно вынести/добавить:
     - цвет узла по `WoundableSeverity` (`Healthy`, `Damaged`, `Broken`, `Loss` и т.д.);
     - выбор по органу (`NetEntity`) или `TargetBodyPart`;
     - сброс выбора (всё тело).
2. **`HealthAnalyzerWindow.xaml/.cs`** — новая компоновка: карта тела + карточки
   показателей/повреждений/тревог/боли; сохранить все текущие данные и локализацию,
   `Populate` оставить источником данных.
3. **`HealthAnalyzerBoundUserInterface`** — отправлять выбранный орган (`NetEntity`) или
   `TargetBodyPart`; сброс — `null`.

### Для арахн и точечного скана

1. **Протокол**: расширить `HealthAnalyzerPartMessage` полем `NetEntity? Part` (орган),
   а `HealthAnalyzerPartMessage.TargetBodyPart` оставить как fallback для старых вызовов.
2. **Сервер**: в `OnHealthAnalyzerPartSelected` при наличии `Part` проверять, что это
   внешний орган с `WoundableComponent` на `owner`, и вызывать
   `BeginAnalyzingEntity(analyzer, owner, part)`.
3. **Состояние UI**: для карты нужны статусы всех внешних органов, а не только
   человеческих `TargetBodyPart`; добавить в `HealthAnalyzerUiState` список/словарь
   `(NetEntity Organ, string Category, WoundableSeverity Severity, string Label)`.
   Можно оставить старый `Body` для совместимости, а новый UI использовать новый список.
4. Статус-долл `AlertSpriteView` как источник карты больше не нужен; для портрета
   достаточно реального спрайта пациента (`SpriteView`).

Затрагиваемые файлы (все Backmen-пути, кроме общих сообщений/системы, где нужны маркеры):

- `Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml/.cs`
- `Content.Client/HealthAnalyzer/UI/HealthAnalyzerBoundUserInterface.cs`
- новый контрол в `Content.Client/Backmen/ReBELL/Medical/…` (или общий с Surgery UI)
- `Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs` (маркеры)
- `Content.Server/Medical/HealthAnalyzerSystem.cs` (маркеры)
- локализация: новые ключи в `Resources/Locale/{en-US,ru-RU}/_backmen/ReBELL/Medical/…`
  (старые ключи не ломаем).

---

## 5. План реализации

1. Расширить данные анализатора: `HealthAnalyzerUiState` + серверный сбор статусов органов
   (включая Arachne), `HealthAnalyzerPartMessage` с `NetEntity? Part`.
2. Вынести/обобщить `BodyMapControl`: поддержка цветов по severity, выбор органов,
   Arachne-силуэт/раскладка, сброс выбора.
3. Переписать `HealthAnalyzerWindow` под концепт (карта, карточки, Damage-полосы,
   алерты-чипы, боль), сохранить все текущие данные.
4. Проверка: человек и арахна, выбор каждой части/спайдер-ноги/брюшка/головогруди,
   возврат ко всему телу, алерты, damage-группы, боль, отсутствие данных/выключенный скан.
5. Скриншоты «до/после».

Если концепт подходит — приступаю к реализации (как с Surgery UI: сначала UI + протокол,
потом проверка на человеке и арахне).
