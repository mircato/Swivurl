# Swivurl: all interface texts in all languages

Please review these translations as a native speaker and software localizer.

**The app.** Swivurl is a Windows app that is registered as the default browser. When the user clicks a link,
rules decide which browser opens it; otherwise a small window (the *picker*) asks. The texts below are its whole
interface: buttons, settings, explanations, tooltips and error messages.

**Languages.** `en` is the original. Review `ar`, `de`, `es` (Spain, but readable everywhere), `fr`, `pt-BR`,
`ru`, `tr` and `zh-Hans` against it.

**What to look for**
- wrong meaning, or something left out;
- wording a native speaker would not use in a Windows program, or that differs from Windows' own terms;
- grammar, spelling, punctuation, and one term translated in two ways;
- buttons and labels that are much longer than they need to be.

**Rules for the texts**
- `{0}`, `{1}` … are values the app fills in (a browser's name, a number, a date). Keep all of them; their order may change.
- `\n` is a line break. Text in backticks starts or ends with a space that must stay.
- Do not translate Swivurl, Windows, Safe Links, Mica, Acrylic, BrowserPicker, file names or command-line switches.
- Tone: German *Sie*, French *vous*, Russian *вы*, Turkish *siz*; Spanish *tú*, Brazilian *você*, Chinese *你*.
- `[one]`, `[few]`, `[many]`, `[other]` are the forms for different numbers. In Arabic the forms are separated by
  slashes: one / two / 3–10 / 11–99 / 100. Where "two" is there twice, the first is for use after another word (genitive).

**Terms used on purpose**

| en | ar | de | es | fr | pt-BR | ru | tr | zh-Hans |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| picker | نافذة الاختيار | Auswahlfenster | selector | sélecteur | seletor | окно выбора | seçim penceresi | 选择窗口 |
| rule | قاعدة | Regel | regla | règle | regra | правило | kural | 规则 |
| private window | نافذة خاصة | privates Fenster | ventana privada | fenêtre privée | janela privativa | приватное окно | gizli pencere | 隐私窗口 |
| notification area | منطقة الإشعارات | Infobereich | área de notificación | zone de notification | área de notificação | область уведомлений | bildirim alanı | 通知区域 |
| tracking | التتبع | Tracking | rastreo | suivi | rastreamento | отслеживание | izleme | 跟踪参数 |
| rewrite (a link) | إعادة كتابة | umschreiben | reescribir | réécrire | reescrever | изменение ссылок | yeniden yazma | 改写 |

**How to answer.** List only what should change, one line each, with the number and the language, like this:

`#42 de: "current text" → "better text" (why, in a few words)`

Do not send back texts that are fine, and say so if a language has no problems.
