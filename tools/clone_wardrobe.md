# Гардероб клонов

Запустите сцену `scenes/character_lab.scene` в режиме Play. В консоли можно использовать имя предмета или полный путь к ресурсу относительно Assets.

```text
clone_clothing_list slot:helmet
clone_clothing_list legion:501st
clone_wear l501_chest
clone_wear models/legions/commander_rex/rex_helmet.clothing
clone_preset l501_helmet,rex_chest,standard_legs,arc_pauldron,rank_plaque,arc_kama,belt_pouches,dc17_holster_rig,chest_ammo_rig,rangefinder_antenna,commander_visor,arc_backpack
clone_remove arc_kama
clone_remove backpack
clone_preset clone_officer_chest,clone_officer_legs,clone_officer_cap,officer_pauldron_501st,rank_plaque_captain,belt_pouches,arc_kama_501st
clone_undress
```

Команды меняют только персонажа вызвавшего их игрока. Для выдачи предметов из игровой логики на хосте используйте компонент `CloneWardrobe`. Метод `LoadPreset(IEnumerable<string>)` применяет комплект целиком. При неизвестном имени состав остаётся прежним. `GetEquipped()` возвращает выбранные предметы без автоматически добавленной поддёвки. Состояние синхронизируется в течение жизни персонажа. Для постоянного хранения инвентаря нужно отдельно сохранить пути ресурсов.

Шлем и фуражка занимают один слот. Цельная форма занимает оба слота брони корпуса и ног. В гардеробе у брони ног нет встроенного ремня. Выберите базовый ремень `base_clone_belt` или тактический `belt_pouches`. Новый ремень заменяет предыдущий. Остальные аксессуары складываются свободно, включая несколько вариантов одной модели. При этом геометрия может пересекаться. Снимите ненужный вариант по имени или очистите весь слот. У офицерского кителя собственный пояс, который остаётся над навесным ремнём.

Офицерский китель `clone_officer_chest` и брюки `clone_officer_legs` можно носить по отдельности и сочетать с бронёй. Фуражка `clone_officer_cap`, кобура `clone_officer_holster` и ранговая планка надеваются отдельно.

Пустой комплект показывает `clone_undersuit`. Для закрытых шлемов автоматически используется вариант без головы. Прозрачный визор кадета оставляет лицо видимым. Имя `clone_underwear` указывает на базовый костюм. Имена `clone_cadet_red`, `clone_cadet_green` и `clone_cadet_yellow` соответствуют вариантам формы с номером 1.

## Обновление каталога и проверки

Запускайте из корня проекта после экспорта моделей. Генератор не требует Blender. При добавлении нового типа снаряжения укажите его слот и категорию в генераторе. Для проверки готового каталога без перезаписи укажите `--check`.

```powershell
python tools/build_clone_clothing_catalog.py
```

Откройте проект в s&box и дождитесь завершения сборки ресурсов. Следующие команды для Windows PowerShell 5.1 запускают принудительную сборку каталога, проверку совместимости через ClothingContainer и тесты во временной сцене. Запускайте вне режима Play.

```powershell
$engine = [Environment]::GetEnvironmentVariable('FACEPUNCH_ENGINE', 'User')
if (!$engine) { $engine = Join-Path ${env:ProgramFiles(x86)} 'Steam/steamapps/common/sbox' }
foreach ($script in 'verify_clone_clothing.cs', 'test_clone_wardrobe.cs') {
    $path = (Resolve-Path "tools/$script").Path.Replace('\','/')
    & "$engine/bin/managed/sbox-cli" --call run_csharp ('{\"path\":\"' + $path + '\"}')
    if ($LASTEXITCODE) { throw $script }
}
python tools/build_clone_clothing_catalog.py --check --compiled
```
