# Оружие клонов

В режиме Play откройте `scenes/clone_wardrobe_test.scene`. В правой панели выберите оружие и позу. Walk, Run и Crouch сохраняют выбор. Кнопки Aim (ADS), Fire, Reload, Jump и Datapad работают независимо от позы. Bind показывает скелет без анимации. Для гранаты Fire запускает бросок, для инструмента — рабочее движение.

В одиночной `character_lab.scene` в редакторе используйте `clone_weapon DC15A`, `clone_weapon DualDC17` или `clone_weapon None`. На сервере источник экипировки вызывает `CharacterPresentation.Equip(CloneWeapon)` от имени хоста. Состояние передаётся через Sync, разовые действия проверяет хост. Attack1, Attack2, Reload и View управляют визуальной частью. Урон, расход боеприпасов и создание снарядов остаются задачей игрового оружия.

## Сборка и тестирование

Запустите из корня репозитория в PowerShell 5.1 с открытым редактором проекта. Генератор использует Python 3, NumPy и SciPy. Файл `human_bind.json` содержит имя, индекс родителя, позицию и кватернион каждой кости из `Sandbox.Animation.Skeleton.Load("models/citizen_human/animgraphs/human.skel").Bones` в порядке скелета. Экспортёр пишет FBX 7.4 и .anim, затем собирает граф из исходного графа датапада. Выходные файлы имеют стабильные GUID.

```powershell
python -B tools/build_clone_combat_anims.py
$cli = "$env:FACEPUNCH_ENGINE/bin/managed/sbox-cli.exe"
foreach ($test in 'verify_clone_clothing','test_clone_wardrobe','verify_clone_combat','render_clone_combat') {
    $request = @{path=(Resolve-Path "tools/$test.cs").Path} | ConvertTo-Json -Compress
    & $cli --call run_csharp $request.Replace('"','\"')
    if ($LASTEXITCODE) { throw $test }
}
& ./tools/clone_combat_sheet.ps1 -Size 1200
```

Проверки выполняются в отдельных временных сценах. Итоговый лист из 16 кадров сохраняется в `../workbench/out/clone_weapon_animgraph_proof.png`. Проверка зазоров использует сечения шлема и центральной части нагрудника 501-го в исходной стойке и ADS. Для других комплектов брони стоит дополнительно проверить посадку в гардеробе.

У старых моделей ствол направлен по +Y, а координаты сокетов уже были пересчитаны из метров при импорте. Флаг Legacy в каталоге компенсирует обе особенности. DC-15S не содержит grip_L, поэтому для него задана опора на коротком цевье. При изменении углов правой кисти синхронизируйте Wrist в каталоге и таблицу положений в генераторе.
