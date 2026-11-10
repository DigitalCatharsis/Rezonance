# REZONANCE - что движок играет для ростера

| персонаж | инструмент | струна | первая нота | клип есть | откуда ответ |
| --- | --- | --- | --- | --- | --- |
| agata | nylon | 52 | vo_nylon_52_plain | да | ростер |
| bartender | nylon | 55 | vo_nylon_55_plain | да | ростер |
| gloria | ukulele | 200 | vo_ukulele_95_plain | да | ростер |
| irena | bass | 55 | vo_bass_55_plain | да | ростер |
| liberty | ukulele | 71 | vo_ukulele_71_plain | да | ростер |
| minerva | bass | 47 | vo_bass_47_plain | да | ростер |
| nika | ukulele | 59 | vo_ukulele_59_plain | да | ростер |
| rem | nylon | 69 | vo_nylon_69_plain | да | ростер |
| ruta | ukulele | 76 | vo_ukulele_76_plain | да | ростер |
| salvator | bass | 35 | vo_bass_35_plain | да | ростер |
| semen | nylon | 59 | vo_nylon_59_plain | да | ростер |
| teren | bass | 52 | vo_bass_52_plain | да | ростер |
| operator | bass | 40 | vo_bass_40_plain | да | ростер |
| player | nylon | 57 | vo_nylon_57_plain | да | ростер |

Реплики без клипа на первой ноте: 0. Пустая клетка инструмента = ответ берётся из таблицы в VNVoiceScore.cs;
строка вне запечённого окна не молчит - партитура сжимает её в окно, и в таблице выше стоит тот клип, который движок попросит на самом деле.

Префикс этой таблицы - `vo_` (тот же префикс партитура даёт и в игре, а берёт она его из Настроек, поле «Тембр голосов»;
меню вне Play всегда печатает заводской `vo_`). Тот же номер ноты в другом тембре - это `vr_`-вариант той же струны, а не другой персонаж.
