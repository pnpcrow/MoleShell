using System.Globalization;
using MoleShell;

namespace ViewSmoke;

internal sealed partial class Scenario
{
    private sealed record Labels(string Profiles, string Add, string Settings, string Editor,
        string Running, string Manual, string Error);

    private static Labels Expected(string locale) => locale switch
    {
        "ko" => new("프로필", "새 프로필 만들기", "설정 (Ctrl+,)", "새 프로필", "세션 2개 실행 중", "직접 실행",
            "시작 이벤트와 종료 이벤트는 서로 달라야 합니다."),
        "en" => new("Profiles", "Create a profile", "Settings (Ctrl+,)", "New profile", "2 sessions running", "Manual",
            "The start and stop events must be different."),
        "ja" => new("プロファイル", "プロファイルを作成", "設定 (Ctrl+,)", "新しいプロファイル", "2 件のセッションを実行中", "手動起動",
            "開始イベントと終了イベントには異なる名前を指定してください。"),
        _ => throw new ArgumentOutOfRangeException(nameof(locale))
    };

    private async Task TestLanguages()
    {
        var automatic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
        {
            "ko" => "ko",
            "ja" => "ja",
            _ => "en"
        };
        await Wait($$"""
            document.documentElement.lang === {{Json(automatic)}} &&
            document.querySelector('#language')?.value === 'auto' &&
            Array.from(document.querySelectorAll('#language option'), o => o.value).sort().join() === 'auto,en,ja,ko'
            """, "Automatic language and supported options on first launch");

        // Finish in Korean so the other documentation previews are independent of the OS.
        foreach (var choice in new[] { "en", "ja", "auto", "ko" })
        {
            var locale = choice == "auto" ? automatic : choice;
            await ChangeLanguage(choice, locale, captureSettings: choice == "ko");
            if (choice == "auto") continue;
            await Capture(choice == "ko" ? "home" : $"home-{choice}");
            await TestLocalizedError(locale);
        }
        Console.WriteLine($"PASS  Automatic language ({automatic}), Korean, English, Japanese, persisted preference and native validation");
    }

    private async Task ChangeLanguage(string choice, string locale, bool captureSettings = false)
    {
        await Click("#settings");
        await Script($$"""
            const select = document.querySelector('#options[open] #language');
            if (!select || select.disabled || !select.getClientRects().length) throw new Error('Language selector unavailable');
            window.smokeState = null;
            select.value = {{Json(choice)}};
            select.dispatchEvent(new Event('change', {bubbles: true}));
            """);
        var labels = Expected(locale);
        await Wait($$"""
            window.smokeState?.language === {{Json(choice)}} && smokeState.locale === {{Json(locale)}} &&
            document.documentElement.lang === {{Json(locale)}} &&
            document.querySelector('#options[open] #language')?.value === {{Json(choice)}} &&
            document.querySelector('#profiles').textContent.includes({{Json(labels.Profiles)}}) &&
            document.querySelector('#add').textContent.trim() === {{Json(labels.Add)}} &&
            document.querySelector('#settings').title === {{Json(labels.Settings)}}
            """, $"Localized settings, labels and native state for {choice} ({locale})");
        if (new Preferences(directory, user).ReadLanguage() != choice)
            throw new Exception($"Expected persisted language {choice} in isolated preferences");
        if (captureSettings) await Capture("settings");
        await Click("#options [data-close]");
    }

    private async Task TestLocalizedError(string locale)
    {
        var labels = Expected(locale);
        await Click("#add");
        await Wait($"document.querySelector('#editor[open] h2')?.textContent.trim() === {Json(labels.Editor)}",
            $"New profile heading in {locale}");
        await Script("""
            const form = document.querySelector('#form');
            form.elements.namedItem('name').value = 'Validation';
            form.elements.namedItem('startEvent').value = 'work.same';
            form.elements.namedItem('stopEvent').value = 'work.same';
            form.dispatchEvent(new Event('input', {bubbles: true}));
            """);
        await Click("#form button[type=submit]");
        await Wait($$"""
            document.querySelector('#editor[open] .error')?.textContent === {{Json(labels.Error)}} &&
            smokeErrors.at(-1) === {{Json(labels.Error)}}
            """, $"Localized host validation in {locale}");
        // Remove only the expected error. Unexpected JS and host failures still fail the suite.
        await Script("smokeErrors.pop()");
        await Click("#editor [data-close]");
    }

    private async Task TestLiveLanguageChanges(string cmdId)
    {
        const string snapshot = """
            JSON.stringify([smokeState.sessions.map(s => [s.id, s.pid, s.profileId, s.exitCode]), smokeState.profiles])
            """;
        var before = await Read<string>(snapshot);
        // Leave a partially typed command at the prompt while dialogs take focus.
        await Input("set /a 4*MOLE_VIEW_");
        await Wait($"{Rows}.includes('4*MOLE_VIEW_')", "Pending CMD input before switching languages");
        foreach (var choice in new[] { "en", "ja", "ko" })
        {
            await ChangeLanguage(choice, choice);
            var labels = Expected(choice);
            await Wait($$"""
                document.querySelector('#status').textContent === {{Json(labels.Running)}} &&
                {{Detail}}.includes({{Json(labels.Manual)}})
                """, $"Active session count and launch reason in {choice}");
            if (await Read<string>(snapshot) != before || await Read<string>(Active) != cmdId ||
                !await Read<bool>($"{Count} === 2 && {Rows}.includes('24690')"))
                throw new Exception($"Switching to {choice} changed the profile, command, session, PID or active buffer");
        }
        await Input("TEST\r");
        await Wait($"{Rows}.includes('49380')", "CMD input survives language changes");
        Console.WriteLine("PASS  Live language changes retain both sessions, PIDs, profile, command and terminal buffer");
    }
}
