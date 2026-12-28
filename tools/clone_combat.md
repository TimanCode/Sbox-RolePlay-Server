# Оружие клонов

В режиме Play откройте `scenes/clone_wardrobe_test.scene`. В правой панели выберите оружие и позу. Walk, Run и Crouch сохраняют выбор. Кнопки Aim (ADS), Fire, Reload, Jump и Datapad работают независимо от позы. Bind показывает скелет без анимации. Для гранаты Fire запускает бросок, для инструмента — рабочее движение.

В одиночной `character_lab.scene` в редакторе используйте `clone_weapon DC15A`, `clone_weapon DualDC17` или `clone_weapon None`. На сервере источник экипировки вызывает `CharacterPresentation.Equip(CloneWeapon)` от имени хоста. Состояние передаётся через Sync, разовые действия проверяет хост. Attack1, Attack2, Reload и View управляют визуальной частью. Урон, расход боеприпасов и создание снарядов остаются задачей игрового оружия.

## Сборка и тестирование

Запустите из корня репозитория в PowerShell 5.1 с открытым редактором проекта. Генератор использует Python 3, NumPy и SciPy. Файл `human_bind.json` содержит имя, индекс родителя, позицию и кватернион каждой кости из `Sandbox.Animation.Skeleton.Load("models/citizen_human/animgraphs/human.skel").Bones` в порядке скелета. Экспортёр пишет FBX 7.4 и .anim, затем собирает граф из исходного графа датапада. Выходные файлы имеют стабильные GUID.

```powershell
python -B tools/build_clone_combat_anims.py
$cli = "$env:FACEPUNCH_ENGINE/bin/managed/sbox-cli.exe"
foreach ($test in 'verify_clone_clothing','test_clone_wardrobe','verify_clone_combat','render_combat_v2','render_bf2_stances') {
    $request = @{path=(Resolve-Path "tools/$test.cs").Path} | ConvertTo-Json -Compress
    & $cli --call run_csharp $request.Replace('"','\"')
    if ($LASTEXITCODE) { throw $test }
}
& ./tools/combat_v2_sheet.ps1
python ../tools/run_full_asset_tests.py
```

Проверки выполняются в отдельных временных сценах. Скрипт PowerShell собирает 32 кадра с бойцом и 8 кадров с кадетом в `clone_combat_fixes_v2_proof.png` и `clone_cadet_hands_fix_proof.png` в папке `../workbench/out`. Проверка зазоров использует сечения шлема и центральной части нагрудника 501-го в исходной стойке и ADS. Для других комплектов брони стоит дополнительно проверить посадку в гардеробе.

У старых моделей ствол направлен по +Y, а координаты сокетов уже были пересчитаны из метров при импорте. Флаг Legacy в каталоге компенсирует обе особенности. Для DC-15S используется модель `dc15a_carbine` с двумя сокетами. Поправки от сокета к месту контакта ладони задаются в `ContactOffset` в дюймах относительно оси ствола. При изменении углов правой кисти синхронизируйте `Wrist` в каталоге и таблицу положений в генераторе. У DC-15A и DC-15S разные длины приклада, поэтому у карабина отдельные клипы прицеливания и отдачи.

Для пересборки пяти стоек BF2 и графа используйте `python -B tools/build_clone_combat_anims.py --bf2-only`. Генератор читает скелет и клипы из `../workbench/bf2_clone_weapon_anims_raw/{metadata,anims_json}`. Скрипт `render_bf2_stances.cs` сохраняет 36 кадров в `../workbench/out/bf2_leg_stances_proof.png`.

У пяти типов бластеров слой `hold` управляет всем телом на земле при `duck < 0.25` и `move_groundspeed < 12` после завершения приземления. Генератор центрирует стойку по лодыжкам и один раз подбирает длину бедра и голени для каждой позы. Высота лодыжки 3,543 дюйма и наклон стопы −0,479° рассчитаны по общей модели ботинок 501-го и Вульфа. При смене модели проверьте пятку и носок в `verify_clone_combat.cs`. Для перехода между стойками Z-6 граф интерполирует цели IK обеих ног.

При приседании, прыжке, приземлении и прицеливании на ходу клипы `*_upper` оставляют ноги базовой анимации. При ходьбе и беге без прицеливания маска `weapon_move` сохраняет часть движения позвоночника от базовой походки. Выстрелы и перезарядка используют маску `upper_body`. За положение левой кисти отвечает `CloneWeaponRig`.
