using System.IO;
using AwesomeAssertions;
using QuickER.AI;
using QuickER.AI.UI;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.AI.UI.ConnectionArea;
using static QuickER.Tests.AI.UI.ConnectionOp;

namespace QuickER.Tests.AI.UI;

internal static partial class ConnectionSettingsRows
{
    /// <summary>キーの行の失敗の文に出る理由</summary>
    internal static class KeyReasons
    {
        /// <summary>打ったキーが、打った接続先に入る</summary>
        public const string SavedToOwnSlot = "打ったキーは、打った接続先へ保存する";

        /// <summary>触っていない接続先のキーが残る</summary>
        public const string OtherSlotKept = "ほかの接続先の保存済みのキーには触れない";

        /// <summary>消す手をやり直す</summary>
        public const string EraseRetried = "「保存」を外した接続先のキーは、消せるまでやり直す";

        /// <summary>打ったキーが欄に戻る</summary>
        public const string TypedKeyShown = "保存できていない打ったキーは、接続先へ戻ると欄に出る";

        /// <summary>すべての手の列で決まりを守る</summary>
        public const string Sequences = "どの手の列でも、キーは打った接続先にだけ渡る";
    }

    /// <summary>手の列の最大の長さ</summary>
    private const int KeySequenceLength = 5;

    /// <summary>API キーの手の列（打つ・空にする・「保存」の切替・接続先の切替・確定・保存の失敗）の行</summary>
    private static IEnumerable<ScenarioRow<ConnectionSettingsCase>> KeySequenceRows() =>
        [
            KeyRow(
                "keys-failed-save-goes-to-its-own-slot",
                "保存に失敗したキーは、接続先を替えた後の確定で、打った接続先へ保存する",
                h =>
                {
                    var run = KeySequence.Play(h, KeyStart.AllReadable, "FTSC");

                    run.Finish();

                    run.Stored(KeySequence.SlotB).Should().Be("saved-b", KeyReasons.OtherSlotKept);
                    run.Stored(KeySequence.SlotA).Should().Be("typed-1", KeyReasons.SavedToOwnSlot);
                }
            ),
            KeyRow(
                "keys-save-turned-off-elsewhere-keeps-failed-slot",
                "保存に失敗したまま接続先を替えて「保存」を外しても、失敗した接続先の保存済みのキーは消えず、新しくも書かない",
                h =>
                {
                    var run = KeySequence.Play(h, KeyStart.AllReadable, "FTSXC");

                    run.Finish();

                    run.Stored(KeySequence.SlotA).Should().Be("saved-a", KeyReasons.OtherSlotKept);
                    run.Stored(KeySequence.SlotB).Should().BeEmpty(KeyReasons.EraseRetried);
                    run.SwitchTo(KeySequence.SlotA);
                    run.Vm.ApiKey.Should().Be("typed-1", KeyReasons.TypedKeyShown);
                }
            ),
            KeyRow(
                "keys-erase-failed-does-not-erase-next-slot",
                "消すのに失敗したまま接続先を替えて確定しても、替えた先の保存済みのキーは消えない",
                h =>
                {
                    var run = KeySequence.Play(h, KeyStart.AllReadable, "FXSC");

                    run.Finish();

                    run.Stored(KeySequence.SlotB).Should().Be("saved-b", KeyReasons.OtherSlotKept);
                    run.Stored(KeySequence.SlotA).Should().BeEmpty(KeyReasons.EraseRetried);
                }
            ),
            KeyRow(
                "keys-erase-failed-is-retried-after-save-turned-on-elsewhere",
                "消すのに失敗したまま接続先を替えて「保存」を入れても、外した接続先のキーを消し、替えた先のキーは残す",
                h =>
                {
                    var run = KeySequence.Play(h, KeyStart.AllReadable, "FXSOC");

                    run.Finish();

                    run.Stored(KeySequence.SlotB).Should().Be("saved-b", KeyReasons.OtherSlotKept);
                    run.Stored(KeySequence.SlotA).Should().BeEmpty(KeyReasons.EraseRetried);
                }
            ),
            KeyRow(
                "keys-emptied-while-save-off-keeps-other-slot",
                "「保存」を外している間にほかの接続先でキー欄を空にしても、その接続先の保存済みのキーは消えない",
                h =>
                {
                    var run = KeySequence.Play(h, KeyStart.AllReadable, "XSEC");

                    run.Finish();

                    run.Stored(KeySequence.SlotB).Should().Be("saved-b", KeyReasons.OtherSlotKept);
                    run.Stored(KeySequence.SlotA).Should().BeEmpty(KeyReasons.EraseRetried);
                }
            ),
            KeyRow(
                "keys-return-shows-unsaved-key",
                "保存に失敗した接続先へ戻ると、打ったキーが欄に出る",
                h =>
                {
                    var run = KeySequence.Play(h, KeyStart.AllReadable, "FTSS");

                    run.Vm.ApiKey.Should().Be("typed-1", KeyReasons.TypedKeyShown);
                }
            ),
            KeyRow(
                "keys-close-saves-every-pending-slot",
                "閉じるときの保存は、2 つの接続先で失敗したキーを両方とも保存し、片方の失敗で残りを止めない",
                h =>
                {
                    var run = KeySequence.Play(h, KeyStart.AllReadable, "FTSFT");
                    run.Failing.Remove(KeySequence.SlotB);
                    run.Vm.SaveSettings();
                    run.Stored(KeySequence.SlotB).Should().Be("typed-2", KeyReasons.SavedToOwnSlot);
                    run.Failing.Clear();
                    run.Vm.SaveSettings();

                    run.Stored(KeySequence.SlotA).Should().Be("typed-1", KeyReasons.SavedToOwnSlot);
                    run.Stored(KeySequence.SlotB).Should().Be("typed-2", KeyReasons.SavedToOwnSlot);
                }
            ),
            .. Enum.GetValues<KeyStart>()
                .Select(start =>
                    KeyRow(
                        $"keys-all-sequences-{StartName(start)}",
                        $"長さ {KeySequenceLength} までのすべての手の列で、キーの行き先の決まりを守る",
                        h =>
                        {
                            var broken = KeySequence
                                .All(KeySequenceLength)
                                .Select(hands => (hands, KeySequence.Play(h, start, hands)))
                                .Select(entry =>
                                {
                                    entry.Item2.Finish();
                                    return (entry.hands, entry.Item2.Violations);
                                })
                                .Where(entry => entry.Violations.Count > 0)
                                .ToList();

                            broken
                                .Take(12)
                                .Select(entry => $"{entry.hands}: {entry.Violations[0]}")
                                .Should()
                                .BeEmpty($"{KeyReasons.Sequences}（破った列 {broken.Count} 本）");
                        }
                    )
                ),
        ];

    private static ScenarioRow<ConnectionSettingsCase> KeyRow(
        string id,
        string description,
        Action<ConnectionSettingsHarness> body
    ) => Row(id, description, [(ApiKey, Change), (ApiKey, CommitKey)], body);

    /// <summary>行の Id に使う、始めの状態の名前</summary>
    private static string StartName(KeyStart start) =>
        start switch
        {
            KeyStart.AllReadable => "all-readable",
            KeyStart.FirstUnreadable => "first-unreadable",
            KeyStart.SecondUnreadable => "second-unreadable",
            _ => throw new ArgumentOutOfRangeException(nameof(start), start, null),
        };

    /// <summary>手の列を始めるときの、保存済みのキーの読めかた</summary>
    private enum KeyStart
    {
        /// <summary>2 つとも読める</summary>
        AllReadable,

        /// <summary>始めの接続先のキーが読めない</summary>
        FirstUnreadable,

        /// <summary>替える先の接続先のキーが読めない</summary>
        SecondUnreadable,
    }

    /// <summary>API キーの手の列 1 本の実行と、キーの行き先の決まりの見張り</summary>
    /// <remarks>
    /// <para>
    /// 手は 1 文字で書く：T＝新しいキーを打つ・E＝欄を空にする・X＝「保存」を外す・O＝「保存」を入れる・S＝もう一方の接続先へ切り替える・
    /// C＝確定・F＝今の接続先の保存を失敗させる（もう 1 度で直る）。
    /// </para>
    /// <para>
    /// 期待は、利用者がした手だけから決める（ViewModel の内部の印を読まない）。接続先は 2 つで、3 つめは同じ形なので並べない。
    /// </para>
    /// </remarks>
    private sealed class KeySequence
    {
        /// <summary>始めの接続先（OpenAI）の保存名</summary>
        public const string SlotA = "OpenAiApiKey";

        /// <summary>もう一方の接続先（Claude）の保存名</summary>
        public const string SlotB = "ClaudeApiKey";

        private const string Hands = "TEXOSCF";

        private readonly Dictionary<string, string> _store = new()
        {
            [SlotA] = "saved-a",
            [SlotB] = "saved-b",
        };
        private readonly HashSet<string> _unreadable = [];
        private readonly Dictionary<string, HashSet<string>> _shown = new()
        {
            [SlotA] = [],
            [SlotB] = [],
        };

        /// <summary>接続先ごとの、最後に打った値（空にしたら空・触っていなければ無い）</summary>
        private readonly Dictionary<string, string> _typed = [];

        /// <summary>「保存」を外した時に選んでいた接続先</summary>
        private readonly HashSet<string> _turnedOff = [];

        /// <summary>外した後、まだ「保存」を入れ直していない接続先</summary>
        private readonly HashSet<string> _mustBeErased = [];

        /// <summary>「保存」が入っている間に欄を空にした接続先（「保存」を外すと、消すのをやめる）</summary>
        private readonly HashSet<string> _emptied = [];

        /// <summary>「保存」が入っている間に決めた、ファイルに入るはずの値（「保存」を外すと、書くのをやめる）</summary>
        private readonly Dictionary<string, string> _mustBeSaved = [];
        private int _typedCount;

        private KeySequence(ConnectionSettingsHarness h, KeyStart start)
        {
            if (start != KeyStart.AllReadable)
            {
                _unreadable.Add(start == KeyStart.FirstUnreadable ? SlotA : SlotB);
            }

            Vm = new ChatConnectionSettingsViewModel(
                AiDialogKind.AiChat,
                settingsStore: h.Store(),
                codexConfigReader: () => new CodexConfigToml(),
                apiKeyLoader: slot =>
                    _unreadable.Contains(slot) ? SavedApiKey.Unreadable : _store[slot],
                apiKeySaver: Save
            );
            Vm.LoadSettings();
            Vm.Initialize();
            _shown[Current].Add(Vm.ApiKey);
        }

        /// <summary>動かしている ViewModel</summary>
        public ChatConnectionSettingsViewModel Vm { get; }

        /// <summary>保存が失敗する接続先</summary>
        public HashSet<string> Failing { get; } = [];

        /// <summary>破った決まり</summary>
        public List<string> Violations { get; } = [];

        private string Current => Vm.ApiProvider == AiProvider.OpenAI ? SlotA : SlotB;

        /// <summary>長さ 1 から <paramref name="length"/> までのすべての手の列（短い順。最初の手で意味の無いものも含む）</summary>
        public static IEnumerable<string> All(int length)
        {
            IEnumerable<string> level = [""];

            for (var i = 0; i < length; i++)
            {
                level = level.SelectMany(prefix => Hands.Select(hand => prefix + hand)).ToList();

                foreach (var hands in level)
                {
                    yield return hands;
                }
            }
        }

        /// <summary>手の列を流す</summary>
        public static KeySequence Play(ConnectionSettingsHarness h, KeyStart start, string hands)
        {
            var run = new KeySequence(h, start);

            foreach (var hand in hands)
            {
                run.Do(hand);
            }

            return run;
        }

        /// <summary>保存されている値（読めないファイルは中身を <c>saved-…</c> のまま持つ）</summary>
        public string Stored(string slot) => _store[slot];

        /// <summary>接続先を選ぶ</summary>
        public void SwitchTo(string slot)
        {
            Vm.ApiProvider = slot == SlotA ? AiProvider.OpenAI : AiProvider.Claude;
            _shown[slot].Add(Vm.ApiKey);
        }

        /// <summary>保存の失敗を全部直して確定し、保存の結果と、戻ったときの欄を確かめる</summary>
        public void Finish()
        {
            Failing.Clear();
            Vm.CommitApiKey();
            Expect(
                Vm.IsSavedApiKeyUnreadable == _unreadable.Contains(Current),
                $"{Current} の「読めない」の印が {Vm.IsSavedApiKeyUnreadable} で、保存済みのキーの読めかたと違う"
            );

            foreach (var slot in new[] { SlotA, SlotB })
            {
                var initial = slot == SlotA ? "saved-a" : "saved-b";
                var stillUnreadable = _unreadable.Contains(slot);

                if (!_typed.ContainsKey(slot) && !_turnedOff.Contains(slot))
                {
                    Expect(
                        _store[slot] == initial,
                        $"触っていない {slot} が {_store[slot]} になった"
                    );
                }
                else if (_mustBeErased.Contains(slot) && !stillUnreadable)
                {
                    Expect(
                        _store[slot] == "",
                        $"「保存」を外した {slot} に {_store[slot]} が残った"
                    );
                }
                else if (_mustBeSaved.TryGetValue(slot, out var expected) && !stillUnreadable)
                {
                    Expect(
                        _store[slot] == expected,
                        $"{slot} に打った {expected} でなく {_store[slot]} が入った"
                    );
                }

                if (stillUnreadable)
                {
                    Expect(_store[slot] == initial, $"読めない {slot} が変わった");
                }
            }

            foreach (var slot in new[] { SlotA, SlotB, SlotA })
            {
                SwitchTo(slot);

                if (
                    _typed.TryGetValue(slot, out var typed)
                    && typed != ""
                    && !_turnedOff.Contains(slot)
                )
                {
                    Expect(
                        Vm.ApiKey == typed,
                        $"{slot} へ戻ると {typed} でなく {Vm.ApiKey} が出た"
                    );
                }
            }
        }

        private void Do(char hand)
        {
            var slot = Current;

            switch (hand)
            {
                case 'T':
                    var typed = $"typed-{++_typedCount}";
                    _typed[slot] = typed;
                    _shown[slot].Add(typed);

                    if (Vm.SaveApiKey)
                    {
                        _mustBeErased.Remove(slot);
                        _emptied.Remove(slot);
                        _mustBeSaved[slot] = typed;
                    }

                    Vm.ApiKey = typed;
                    break;
                case 'E' when Vm.ApiKey != "":
                    _typed[slot] = "";

                    if (Vm.SaveApiKey)
                    {
                        _emptied.Add(slot);
                        _mustBeSaved[slot] = "";
                    }

                    Vm.ApiKey = "";
                    break;
                case 'X' when Vm.SaveApiKey:
                    _mustBeSaved.Clear();
                    _emptied.Clear();
                    _turnedOff.Add(slot);
                    _mustBeErased.Add(slot);
                    Vm.SaveApiKey = false;
                    break;
                case 'O' when !Vm.SaveApiKey:
                    _mustBeErased.Remove(slot);

                    if (Vm.ApiKey == "")
                    {
                        _emptied.Add(slot);
                    }

                    if (_typed.TryGetValue(slot, out var shown) && Vm.ApiKey == shown)
                    {
                        _mustBeSaved[slot] = shown;
                    }

                    Vm.SaveApiKey = true;
                    break;
                case 'S':
                    SwitchTo(slot == SlotA ? SlotB : SlotA);
                    break;
                case 'C':
                    Vm.CommitApiKey();
                    break;
                case 'F':
                    if (!Failing.Remove(slot))
                    {
                        Failing.Add(slot);
                    }

                    break;
            }
        }

        /// <summary>保存の関数へ渡った値を、利用者の手から決めた決まりと比べてから保存する</summary>
        private void Save(string slot, string value)
        {
            if (value != "")
            {
                Expect(
                    _shown[slot].Contains(value),
                    $"{slot} へ、そこで打っていない {value} を渡した"
                );
                Expect(Vm.SaveApiKey, $"「保存」を外しているのに {slot} へ {value} を渡した");
            }
            else
            {
                _typed.TryGetValue(slot, out var typed);
                Expect(
                    _mustBeErased.Contains(slot) || _emptied.Contains(slot) || _store[slot] == "",
                    $"{slot} で、「保存」を外しても、「保存」を入れたまま空にしてもいないのに消した"
                );
                Expect(
                    !_unreadable.Contains(slot) || (typed ?? "") != "",
                    $"読めない {slot} を、新しいキーが無いまま消した"
                );
            }

            if (Failing.Contains(slot))
            {
                throw new IOException("disk");
            }

            _store[slot] = value;
            _unreadable.Remove(slot);
        }

        private void Expect(bool holds, string violation)
        {
            if (!holds)
            {
                Violations.Add(violation);
            }
        }
    }
}
