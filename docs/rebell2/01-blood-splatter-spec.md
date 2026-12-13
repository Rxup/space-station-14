# 01 — Спека: остаточные брызги крови (MVP → v2)

Статус: черновик v0.1
Родительский документ: [00-visual-overhaul-plan.md](00-visual-overhaul-plan.md)
Область: `Content.*/Backmen/ReBELL/Gore`, `Resources/Prototypes/_Backmen/ReBELL/Gore`, локализация `_backmen/ReBELL/gore.ftl`

---

## 1. Цель и «ощущение»

После попадания по персонажу на окружении **остаётся кровь**: капли на полу, брызги на стенах,
направленные от источника удара; цвет — от реагента крови; у следа есть ДНК и реагенты; след
смывается и живёт по бюджету.

Ощущение, к которому стремимся: игрок бьёт куклу в коридоре — и коридор **запоминает** это.
Каждый следующий бой в этой комнате идёт уже «по крови». Кровь — след события, а не украшение.

### Не-цели

- не заменяем `PuddleSystem` и не пишем физику жидкости;
- не меняем формат `DecalGrid` из апстрима (только публичное API `TryAddDecal`/`GetDecalsInRange`);
- не делаем кровь на стенах через декали (технически невозможно — см. §6);
- не трогаем баланс урона.

---

## 2. Триггер: вследствие чего появляется след

### 2.1 Один вход — `BeforeDamageChangedEvent`

Шина событий Robust допускает **только одного подписчика на пару (компонент, событие)** —
вторая подписка бросает `Duplicate Subscriptions` на старте сервера. Поэтому выбор события
не свободный:

| Событие | Пара | Занято? |
|---|---|---|
| `DamageDealtEvent` | `BloodstreamComponent` | свободно, но поднимается только у существ с backmen damage-model |
| `DamageChangedEvent` | `BloodstreamComponent` | **занято** `SharedBloodstreamSystem` |
| `BeforeDamageChangedEvent` | `BloodstreamComponent` | свободно, поднимается у любого `DamageableComponent` до резистов |

Итог: слушаем `BeforeDamageChangedEvent` на `BloodstreamComponent` — он есть у всех, кому есть
чем брызгать, и работает в том числе для мобов без damage-model. `MeleeHitEvent` и
`ProjectileHitEvent` не нужны: `Origin` уже приходит в событии.

| Источник | Поведение |
|---|---|
| Пуля, лазер, удар, взрыв | общий путь, шанс 40% |
| Кровотечение | `TickBleed`, 100%, капли по пути движения (v2) |
| Гиб | `BeingGibbedEvent`, залп 4–8 следов (v2) |

### 2.2 Фильтры — до броска кубика

- у жертвы есть `BloodstreamComponent` (роботы, скелеты, призраки отсекаются);
- урон физический: `Blunt`, `Slash`, `Pierce` (для `Heat` — отдельный профиль «ожог» позже);
- урон ≥ 4, иначе царапины заспамят станцию;
- `rebell.gore_intensity >= 1`;
- троттлинг: не чаще одного броска на сущность за 0.35 с.

### 2.3 Вероятность

База 40%, но масштабируем по силе удара — иначе ПП заливает стену за секунду:

```
chance = 0.4 * clamp(damage / 10, 0.5, 1.5)

урон 4–10   → 20–40%
урон 10     → 40%   (базовый случай)
урон 15+    → 60%
```

Шанс работает вместе с троттлингом: при 8 выстрелах в секунду бросок случается ~3 раза/с,
а след — в среднем 1.2 раза/с, и это уже упирается в лимит 3 следа на тайл.

### 2.4 Поиск поверхности в радиусе 2 тайлов

Поверхность — это стена (тег `Wall`) **или окно** (тег `Window`): окна тоже заякорены на тайле
и висят на `WallTops`, поэтому кровь на них ложится той же сущностью.

```
hitDir = normalize(victimPos - originPos)   // кровь летит от стрелка
for dx in -2..2, dy in -2..2:
    tile = victimTile + (dx, dy)
    if tile == victimTile: continue
    if нет заякоренной сущности с тегом "Wall" или "Window": continue
    dirToWall = normalize(surfaceTileCenter - victimPos)
    if angle(dirToWall, hitDir) > 75°: continue
    if distance > 2.0: continue
    if на тайле висит другой wall-mount (плакат/АПЦ): continue
    if это узкое (quarter) окно: continue
    if следов на тайле уже 3: continue
    candidates += (tile, distance, angle)
pick nearest, при равенстве — random
```

- нет `Origin` — не спавним (такие источники отсечены фильтрами раньше);
- кандидатов нет — просто ничего не делаем (пол — отдельный тир, см. §5);
- берём тайл сущности-поверхности, а не её спрайт: высота и форма не важны;
- узкие quarter-окна (`WindowDirectional`) пропускаем: они рисуются на глубине `Mobs`,
  кровь под ними не видна и не кликается.

### 2.5 Порядок операций (только сервер)

```
DamageDealtEvent
  → фильтры (§2.2)                     ← дешёвые проверки первыми
  → бросок (§2.3)
  → поиск стены (§2.4)                 ← 5×5 тайлов, без физики
  → SpawnAttachedTo("BloodSplatterWall", wallCoords, rotation: Angle.FromWorldVec(victimPos - wallPos))
  → BloodSplatterComponent(Dna, Reagents, SpawnedAt)
  → ForensicsComponent.DNAs.Add(dna)
```

### 2.6 Почему не `EntityLookupSystem.GetEntitiesInRange`

Перебор 5×5 тайлов через `_map.GetAnchoredEntitiesEnumerator` дешевле запроса по физике и не
зависит от коллизий: стены — статические заякоренные сущности, их и так перебирает
`WallMountDunGen`. Для 200 игроков в бою это разница в пользу тайлов.

---

## 3. Пол: количество и разлёт

```
amount = clamp(damage / 8, 0, 4)            // 1–4 капли на всплеск
dir    = normalize(victimPos - originPos)
angle  = atan2(dir) + random(-25°, +25°)
pos    = victimPos + dir * random(0.2, 0.6)
jitter = random(-0.18, 0.18)
```

- **Пол** — декаль `BloodSplatter` с `rotation = angle` и цветом крови (см. §5).
- **Оверкилл** (урон > 2× остатка HP): `amount *= 2`, разлёт ×1.5, плюс лужа через `TrySpillAt`.
- Стена обрабатывается отдельно и раньше (§2.4): если она нашлась — пол не заляпываем,
  чтобы не дублировать след.

---

## 4. Цвет крови

1. Берём реальный раствор крови: `SolutionContainer.ResolveSolution(uid, bloodstream.BloodSolutionName, ...)`.
2. Цвет — как у лужи: `solution.GetColorWithout(_prototypeManager, standoutReagents)` (см.
   `SharedPuddleSystem`), иначе `bloodstream.BloodReferenceSolution` → `ReagentPrototype.SubstanceColor`.
3. Fallback — `#8A0303`.
4. Прозрачность: 0.35–0.80 (случайно), чтобы слои не превращались в сплошное пятно.
5. Синтетическая кровь/масло/кислота — цвет из профиля (`GoreProfilePrototype`), не хардкод.

---

## 5. Пол: декали (MVP)

```csharp
// Content.Server/Backmen/ReBELL/Gore/GoreSystem.Server.cs
if (!_decal.TryAddDecal(
        id: "BloodSplatter",
        coordinates: coords,
        decalId: out _,
        color: bloodColor,
        rotation: angle,
        zIndex: 1,
        cleanable: true))
    return;
```

Прототип (новый файл `Resources/Prototypes/_Backmen/ReBELL/Gore/decals.yml`):

```yaml
- type: decal
  id: BloodSplatter
  tags: ["blood"]
  defaultCleanable: true
  defaultCustomColor: true
  defaultSnap: false
  sprite:
    sprite: _Backmen/ReBELL/Gore/blood.rsi
    state: splatter
```

Требования к спрайту: 32×32, прозрачный фон, «рваные» края, направленность читается при повороте,
8 состояний (`splatter-0..7`) — этого достаточно, чтобы повторы не бросались в глаза.

**Лимит на тайл** (декали):

```csharp
var existing = _decal.GetDecalsInRange(grid, pos, distance: 0.5f, d => d.Id.StartsWith("Blood"));
if (existing.Count >= MaxDecalsPerTile) return;
```

`GetDecalsInRange` — публичное API `SharedDecalSystem`, отдельный счётчик не нужен.

---

## 6. Стены — по образцу плакатов и флагов (без декалей)

Декали в SS14 хранятся в `DecalGridComponent` **на гриде** и рисуются `DecalOverlay` в плоскости
пола (`GridOverlay`), под сущностями — на стену декаль не ляжет. Но отдельного «стенного рендера»
и не нужно: в игре уже есть сущности, которые висят на стенах и рисуются корректно — **плакаты**
(`Resources/Prototypes/Entities/Structures/Wallmounts/Signs/posters.yml`, база `BaseSign`),
**таблички** и **флаги** (`_Backmen/.../banners.yml`). Разбираем, из чего это собрано:

| Элемент | Зачем нужен |
|---|---|
| `Transform.anchored: true` | сущность стоит на тайле стены |
| `Sprite.drawdepth: WallTops` / `WallMountedItems` | рисуется поверх стены (`Walls = Default-2`) |
| `Sprite.snapCardinals: true` | спрайт держит кардинальное направление при повороте |
| `Transform.LocalRotation` | сторона стены (0° = юг, дальше по часовой) |
| `WallMount.arc` | только для взаимодействия (снять плакат); для крови не нужен |
| `Rotatable` | для редактора карт; при динамическом спавне не обязателен |
| `RandomSprite` | сервер выбирает случайный state на `MapInit` → варианты без единой строки кода |
| `WallMountDunGen` | готовый пример автоспавна: `SpawnEntitiesAttachedTo(gridPos, protoNames)` |

Вывод: **брызги на стене — такая же сущность, как плакат**, только без `Clickable`,
`Destructible` и `WallMount`. Спрайт рисуется по центру тайла (как плакат), поворот делает
`LocalRotation` — ручные `SetOffset`/`SetDrawDepth` не нужны.

```yaml
- type: entity
  id: BloodSplatterWallBase
  abstract: true
  placement:
    mode: SnapgridCenter
  categories: [ HideSpawnMenu ]
  components:
  - type: Transform
    anchored: true
  - type: Sprite
    drawdepth: WallTops
    snapCardinals: true
    sprite: _Backmen/ReBELL/Gore/blood_wall.rsi
    layers:
    - state: splatter
      map: [ "base" ]
  - type: RandomSprite
    available:
    - base:
        splatter-0: null
        splatter-1: null
        splatter-2: null
        splatter-3: null
  - type: BloodSplatter      # наш компонент: ДНК, реагенты, время спавна
```

Спавн — ровно как у плакатов в `WallMountDunGen`:

```csharp
var stain = SpawnAttachedTo("BloodSplatterWall", wallCoords, rotation: angle);
EnsureComp<BloodSplatterComponent>(stain);
EnsureComp<ForensicsComponent>(stain).DNAs.Add(dna);
```

`SpawnAttachedTo` привязывает сущность к гриду и ставит её на тайл; компонент `Forensics` даёт
ДНК «бесплатно», как у предметов.

### Как выбрать стену и поворот

```
1. тайл жертвы T; направление удара D = normalize(victimPos - originPos)
2. кандидаты — 4 соседних тайла (N/E/S/W)
3. оставляем те, где есть заякоренная сущность с тегом Wall на том же гриде
4. оставляем те, чьё направление от T попадает в конус ±90° от D;
   если пусто — любая стена; если стен нет — только пол
5. угол = Angle.FromWorldVec(victimWorldPos - wallWorldPos)   // 0° = юг
6. SpawnAttachedTo(proto, wallCoords, rotation: angle)
```

**Занятость тайла:** если на тайле стены уже висит плакат/табличка (`WallMountComponent`),
тайл пропускаем — плакат рисуется выше (`WallMountedItems = Default+2`) и всё равно перекроет
брызги. Это же правило не даёт громоздить кровь поверх крови: не больше 3 следов на тайл.

- без коллизии, без `Clickable`, без взаимодействия — след не должен мешать кликать;
- `BloodSplatterComponent` хранит `TimeSpan SpawnedAt`, `string? Dna`, `HashSet<string> Reagents`,
  `bool Dried` (через N минут спрайт меняется на «засохший» и цвет темнеет);
- след **иммутабелен** после спавна → нет `Dirty()` каждый тик.

---

## 7. Бюджет и тримминг

| Лимит | Значение | Механизм |
|---|---|---|
| Декалей крови на тайл | 8 | `GetDecalsInRange` перед спавном |
| `BloodSplatterWall` на тайл стены | 3 | `Dictionary<(grid, tile), int>` в `GoreBudgetSystem` |
| `BloodSplatterWall` на грид | 2048 | очередь по времени, удаляем старейшие |
| TTL следа на стене | 15 мин | очередь + `Update` раз в секунду |
| Частота всплесков | 4/с на сущность | троттлинг |

`GoreBudgetSystem`:
- `Dictionary<(EntityUid Grid, Vector2i Tile), int>` + глобальная `Queue<EntityUid>`;
- при превышении — `QueueDeletion` старейшего, декремент счётчика;
- `Update` раз в секунду (не каждый кадр).

Ориентир: след — это обычная сущность размером с плакат, а плакатов на станции сотни,
так что 2048 на грид — с большим запасом. Основной расход не рендер, а спавн/удаление,
поэтому TTL важнее лимита.

---

## 8. Форензика и уборка тряпкой (как лужи)

Проверил лужи — чистит именно `AbsorbentComponent`, а не что-то отдельное:

- `RagItem` («damp rag») — `Absorbent { pickupAmount: 15 }`, `UseDelay 1.5`, ёмкость `absorbed` 30u;
  в прототипе воды по умолчанию нет, тряпка мочится у раковины/бака
  (двусторонний обмен с `RefillableSolutionComponent` в `TryRefillableInteract`);
- швабра (`MopItem`, `AdvMopItem`) — тот же `AbsorbentComponent`, значит один код закрывает оба;
- `SharedAbsorbentSystem.OnAfterInteract` → `Mop` → `TryPuddleInteract`:
  требует `PuddleComponent`, **воду в тряпке** (`mopping-system-no-water`), обменивает воду на кровь,
  играет `PickupSound`, сбрасывает `UseDelay`, делает `DoLunge` и удаляет лужу, когда она опустела;
- `TryFootStepInteract` — готовый прецедент «декаль-сущность, которую стирают тряпкой»:
  сканирует 0.25 тайла вокруг цели и удаляет `FootPrintComponent` с тем же звуком/анимацией.
  То есть в форке уже расширяли систему луж под мелкие сущности — делаем так же.

### Как чистим след

Подписка на `AbsorbentComponent, AfterInteractEvent` **невозможна**: эта пара уже занята
`SharedAbsorbentSystem`, а шина разрешает одного подписчика на пару (проверено — сервер падает
с `Duplicate Subscriptions for comp=AbsorbentComponent, event=AfterInteractEvent`).
Поэтому чистим с целевой стороны: у следа есть `Clickable`, и он ловит `InteractUsingEvent`.

```csharp
// Content.Server/Backmen/ReBELL/Gore/BloodSplatterSystem.cs
SubscribeLocalEvent<BloodSplatterComponent, InteractUsingEvent>(OnSplatterInteract);

private void OnSplatterInteract(Entity<BloodSplatterComponent> ent, ref InteractUsingEvent args)
{
    if (args.Handled || !TryComp<AbsorbentComponent>(args.Used, out var absorbent))
        return;

    var useDelay = CompOrNull<UseDelayComponent>(args.Used);
    if (useDelay != null && _useDelay.IsDelayed((args.Used, useDelay)))
        return;

    // вода обязательна, как у луж
    if (!_solutions.TryGetSolution(args.Used, absorbent.SolutionName, out var absorber) || absorber is null)
        return;

    var water = absorber.Value.Comp.Solution.GetTotalPrototypeQuantity("Water");
    if (water <= FixedPoint2.Zero)
    {
        _popups.PopupEntity(Loc.GetString("mopping-system-no-water", ("used", args.Used)),
            args.Used, args.User);
        return;
    }

    // стираем весь тайл: след + соседние в радиусе 0.75 (как следы ног)
    _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 0.75f, _stainBuffer, LookupFlags.Uncontained);
    ...
    args.Handled = true;
}
```

На каждый след:

1. списывает 1u воды из тряпки (`SplitSolutionWithOnly`);
2. переносит кровь следа в `absorbed` тряпки (`AddSolution`) — тряпка становится уликой;
3. `EnsureComp<ForensicsComponent>(rag).DNAs.Add(stain.Dna)`;
4. `SpawnAttachedTo(MoppedEffect, coords)` (искры/блик), `PlayPvs(PickupSound)`;
5. `QueueDel(stain)`, `UseDelay` сбрасывается на тряпке.

- `Clickable` у следа — единственный минус: он попадает в клик-мапу и контекстное меню.
  Плата за то, что не нужно править вендорный `SharedAbsorbentSystem`.
- Сквозь `Clickable` не ломается клик по стене: след — та же сущность-сосед по тайлу, стена
  остаётся кликабельной на пикселях, не закрытых кровью.
- Спейс-клинер и мыло — **v2** (реагентное растворение), сейчас не трогают.
- Декали пола форензику не держат → **v2**: важные следы (место убийства, обильное кровотечение)
  спавним и на полу сущностью, ниже `Puddles`, чтобы лужа перекрывала.

---

## 9. Сеть и предсказание

- `BloodSplatterWall` и декали спавнит **только сервер** (это состояние мира).
- Косметика (партиклы брызг, звук) — предсказанно на клиенте, чтобы удар ощущался мгновенно.
- После спавна след не меняется (кроме «засох» по серверному таймеру) → нет `Dirty()` каждый тик.
- PVS сам отсекает далёкие следы.

---

## 10. Настройки

| CVar | Значения | Эффект |
|---|---|---|
| `rebell.gore_intensity` | 0 / 1 / 2 | 0 — ничего; 1 — только пол, без стен и расчленения; 2 — полный. **Реализовано** (`ReBELLCVars`) |
| `rebell.gore_stains_ttl` | минуты | пока константа `StainLifetime = 15 мин` в системе |
| `rebell.gore_max_stains` | число | пока константа `MaxStainsPerTile = 3`, лимита на грид нет |

---

## 11. Критерии приёмки (MVP — пол)

- [ ] Удар в куклу в коридоре → на полу появляется 1–4 брызги, направленные от удара.
- [ ] Цвет совпадает с цветом крови жертвы (человек/ксено/синтетик).
- [ ] Брызги не появляются от удушения, кислоты и у бескровных (скелет/робот).
- [ ] На тайле не больше 8 декалей крови; старые не вытесняют предметы.
- [ ] Мокрая тряпка/швабра стирает след; сухая — попап «нет воды», как у луж.
- [ ] `rebell.gore_intensity 0` полностью выключает систему.
- [ ] 30 игроков, 10 минут боя: просадка FPS ≤ 5% относительно билда без крови.
- [ ] Тесты: integration «урон → декаль», «уборка → нет декали».

## 12. Критерии приёмки (v1 — стены)

- [ ] Урон 10 по человеку у стены → в 40% случаев появляется след; серия из 10 ударов даёт 3–5 следов.
- [ ] Стена ищется в радиусе 2 тайлов в конусе 75° от направления удара.
- [ ] След повёрнут к комнате (`LocalRotation = Angle.FromWorldVec(victim - wall)`), не вылезает за тайл.
- [ ] След не мешает ходьбе и стрельбе (нет коллайдера), но кликабелен — это нужно для уборки.
- [ ] ДНК на следе читается сканером.
- [ ] Тайлы, занятые плакатами/табличками, пропускаются.
- [ ] Не больше 3 следов на тайл стены, 2048 на грид; старые исчезают, засохшие темнеют.
- [ ] Тряпка стирает след, тратит воду, забирает кровь и ДНК жертвы; швабра работает так же.

---

## 13. Этапы

| Этап | Объём | Дни |
|---|---|---|
| **MVP** | декали пола, направление, цвет, лимиты, уборка, CVar, integration-тесты | 3–5 |
| **v1 ✅** | `BloodSplatterWall` на стенах по образцу плакатов, цвет, ДНК, TTL, лимит на тайл, тряпка | сделано |
| **v2** | следы на полу как сущности, капли с лужи, дорожка от кровотечения, засохшая кровь | 3–5 |

---

## 14. Файлы

**Новые (уже в ветке):**

```
Content.Shared/Backmen/ReBELL/Gore/BloodSplatterComponent.cs
Content.Shared/Backmen/CCVar/CCVars.cs
Content.Server/Backmen/ReBELL/Gore/BloodSplatterSystem.cs
Content.Client/Backmen/ReBELL/Gore/BloodSplatterVisualizerSystem.cs
Resources/Prototypes/_Backmen/ReBELL/Gore/splatters.yml
Resources/Locale/en-US/_backmen/ReBELL/gore.ftl
Resources/Locale/ru-RU/_backmen/ReBELL/gore.ftl
```

**Планируется:**

```
Content.Shared/Backmen/ReBELL/Gore/GoreProfilePrototype.cs   # плоть/мех/ксено/растения
Content.Server/Backmen/ReBELL/Gore/GoreBudgetSystem.cs       # лимит на грид + тримминг
Content.Server/Backmen/ReBELL/Gore/GoreDecalSystem.cs        # брызги на полу
Resources/Prototypes/_Backmen/ReBELL/Gore/decals.yml
Resources/Textures/_Backmen/ReBELL/Gore/blood.rsi            # декали пола
Resources/Textures/_Backmen/ReBELL/Gore/blood_wall.rsi       # стены, 32×32, по центру тайла
```

**Изменяемые (помечать `// start-backmen: tag` / `// end-backmen: tag`):**

- `Content.Shared/Body/Systems/SharedBloodstreamSystem.cs` — хук на `TryBleedOut`/`TickBleed` (v2);
- `Content.Server/Forensics/Systems/ForensicsSystem.cs` — только если нужно чистить стены (не потребовалось).

---

## 15. Риски и открытые вопросы

1. **Читаемость**: след должен выглядеть «на стене», а не «на полу под стеной» — нужен арт-тест
   с 4 поворотами и тенями. Плакаты эту геометрию уже решили, повторяем её.
2. **Диагональные стены** (`WallDiagonalBase`): четырёх ортогональных направлений недостаточно —
   либо не спавним на них, либо добавляем 4 диагональных угла.
3. **Плакаты перекрывают след** (`WallMountedItems = Default+2` выше `WallTops = Default-1`) —
   пока просто пропускаем такие тайлы; в v2 можно рисовать «заляпанный плакат» отдельным стейтом.
4. **Кровь на трупах и предметах** — отдельная фича (A6), здесь не делаем.
5. **TTL 15 минут** — окно для детектива или слишком долго? Решается плейтестом.
6. **Кровь после смены раунда** — удаляется вместе с гридом, отдельных действий не нужно.

---

## 16. Статус реализации (ветка `Rework-UI`)

**Сделано:**

- `BloodSplatterComponent` (shared, networked: `Color`, `Dna`; серверные `SpawnedAt`, `Reagents`).
- `BloodSplatterSystem` (server): триггер `BeforeDamageChangedEvent` на `BloodstreamComponent`,
  фильтры (физический урон ≥ 4, троттлинг 0.35 с, `rebell.gore_intensity`), шанс
  `0.4 × clamp(damage/10)`, поиск поверхности в 5×5 тайлах (радиус 2, конус 75°, ближайшая),
  стены (`Wall`) **и окна** (`Window`), пропуск тайлов с плакатами/АПЦ и занятых (>3 следов),
  спавн `BloodSplatterWall` с поворотом `Angle.FromWorldVec(victim - wall)`,
  цвет/ДНК/кровь из bloodstream, `ForensicsComponent`, TTL 15 минут,
  уборка мокрой тряпкой/шваброй через `InteractUsingEvent` (+вода, +кровь и ДНК на тряпку).
- `BloodSplatterVisualizerSystem` (client): цвет на `ComponentStartup`/`AfterAutoHandleStateEvent`
  и `RenderOrder = 1`, чтобы кровь рисовалась поверх окон (окна тоже `WallTops`).
- Прототип `BloodSplatterWall` (по образцу плакатов, `WallMount`, `RandomSprite` на 6 состояний
  `Fluids/splatter.rsi` — плейсхолдер до арта).
- `ReBELLCVars.GoreIntensity` (`rebell.gore_intensity`).
- Сборка `Content.Server` / `Content.Client` / `Content.YAMLLinter` зелёная, YAML-линтер чистый.

**Осталось (по приоритету):**
1. Арт: `blood_wall.rsi` (8 состояний + подтёки) вместо `Fluids/splatter.rsi`.
2. Интеграционный тест «урон → след», «тряпка → пусто».
3. Брызги на полу (декали) и лимит на грид (2048) с триммингом.
4. Партиклы/звук в момент попадания.
5. Профили `GoreProfilePrototype` (мех/ксено/кислота) вместо чистого цвета крови.
6. «Засохший» стейт через 15 минут вместо простого удаления.

### Грабли, найденные на первом плейтесте

1. **Клик по следу не доходил до `InteractUsingEvent`.** Стена того же тайла перекрывала луч
   проверки дистанции (`InRangeUnobstructed`), поэтому ни уборки, ни попапа «нет воды» не было.
   Лечится `WallMount` на следе — движок специально игнорирует заякоренные сущности тайла
   для wall-mount'ов («permits interactions with wall mounted entities»).
2. **Выстрелы не давали брызг.** В фильтре стоял `Pierce`, а тип урона в прототипах —
   `Piercing` (`Resources/Prototypes/Damage/types.yml`). Список физических типов:
   `Blunt`, `Slash`, `Piercing`.
3. **Кровь на окнах.** Окна (`Tag Window`) тоже `WallTops`, поэтому пришлось: включить их
   в поиск поверхности, не считать само окно «чужим wall-mount'ом», поднять `RenderOrder`
   до 1 на клиенте (иначе окно рисуется поверх брызг) и пропускать quarter-окна
   (`WindowDirectional` — у них `drawdepth: Mobs`, кровь под ними не видна и не кликается).
