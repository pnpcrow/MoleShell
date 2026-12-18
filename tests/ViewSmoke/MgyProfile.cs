using System.Text.Json;

namespace ViewSmoke;

internal sealed partial class Scenario
{
    private async Task CaptureMgyProfile(string output)
    {
        var originalSize = host.ClientSize;
        try
        {
            var scale = await Read<double>("window.devicePixelRatio");
            host.ClientSize = new Size(originalSize.Width, (int)Math.Ceiling(970 * scale));
            await Click("#add");
            await Wait("""
                document.documentElement.lang === 'ko' && document.querySelector('#editor').open &&
                document.fonts.status === 'loaded' && window.innerHeight >= 950
                """, "Korean profile editor");
            await Script("""
                const form = document.querySelector('#form');
                const field = name => form.elements.namedItem(name);
                field('name').value = 'Multigravity Gateway';
                field('shell').value = 'auto';
                field('command').value = 'mgy';
                field('enabled').checked = true;
                field('onStartup').checked = false;
                field('process').value = 'Antigravity.exe';
                field('stopOnExit').checked = true;
                field('startEvent').value = field('stopEvent').value = '';
                form.dispatchEvent(new Event('input', {bubbles: true}));
                document.activeElement.blur();
                const scroll = form.querySelector('.scroll');
                if (scroll.scrollHeight > scroll.clientHeight || field('stopOnExit').disabled)
                    throw new Error('Incomplete process-trigger preview');
                """);

            // Capture the actual dialog at double resolution, with a small margin.
            var clip = await Read<JsonElement>("""
                (() => {
                    const r = document.querySelector('#editor').getBoundingClientRect();
                    return {x:Math.floor(r.x)-18, y:Math.floor(r.y)-18,
                        width:Math.ceil(r.width)+36, height:Math.ceil(r.height)+36, scale:2/devicePixelRatio};
                })()
                """);
            var result = await web.CallDevToolsProtocolMethodAsync("Page.captureScreenshot",
                JsonSerializer.Serialize(new { format = "png", clip }));
            using var image = JsonDocument.Parse(result);
            Directory.CreateDirectory(output);
            await File.WriteAllBytesAsync(Path.Combine(output, "mgy-profile.png"),
                image.RootElement.GetProperty("data").GetBytesFromBase64());
        }
        finally
        {
            // This example must never be saved or launched, even when capture fails.
            await Script("document.querySelector('#editor').close()");
            host.ClientSize = originalSize;
        }
        await Wait("smokeState.profiles.length === 0 && smokeState.sessions.length === 0", "Discard mgy preview");
        Console.WriteLine("PASS  Multigravity Gateway profile preview discarded without saving or running it");
    }
}
