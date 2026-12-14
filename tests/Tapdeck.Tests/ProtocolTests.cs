using System.Text;
using Tapdeck.Core.Model;
using Tapdeck.Core.Protocol;
using Tapdeck.Core.Server;

namespace Tapdeck.Tests;

public class ProtocolTests
{
    private static Inbound? Parse(string json) => Inbound.Parse(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void Parses_each_phone_message()
    {
        Assert.Equal(new HelloMessage(1, "dev", "key"), Parse("{\"t\":\"hello\",\"v\":1,\"device\":\"dev\",\"key\":\"key\"}"));
        Assert.Equal(new PairMessage(1, "code", "iPhone"), Parse("{\"t\":\"pair\",\"v\":1,\"code\":\"code\",\"name\":\"iPhone\"}"));
        Assert.Equal(new PressMessage("mic", 7), Parse("{\"t\":\"press\",\"k\":\"mic\",\"s\":7}"));
        Assert.Equal(new PingMessage(3), Parse("{\"t\":\"ping\",\"s\":3}"));
        Assert.Equal(new VisibleMessage(true), Parse("{\"t\":\"visible\",\"on\":true}"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"t\":5}")]
    [InlineData("{\"t\":\"run\",\"command\":\"format c:\"}")]
    [InlineData("{\"t\":\"press\"}")]
    public void Ignores_malformed_and_unknown_messages(string json)
    {
        Assert.Null(Parse(json));
    }

    [Fact]
    public void Ignores_oversized_messages()
    {
        var big = "{\"t\":\"ping\",\"pad\":\"" + new string('x', Inbound.MaxBytes) + "\"}";
        Assert.Null(Parse(big));
    }

    [Fact]
    public void The_phone_view_never_contains_commands_paths_or_text()
    {
        var deck = DefaultDeck.Create();
        deck.Pages[0].Keys[9] = new Key { Id = "s", Label = "Tests", Action = new ActionSpec { Type = ActionTypes.Script, Command = "secret-command --token abc" } };
        deck.Pages[0].Keys[10] = new Key { Id = "o", Label = "Repo", Action = new ActionSpec { Type = ActionTypes.Open, Target = @"C:\Users\me\secret-repo" } };
        deck.Pages[0].Keys[11] = new Key { Id = "t", Label = "Sig", Action = new ActionSpec { Type = ActionTypes.Text, Text = "my private signature" } };

        var json = Outbound.Deck(PhoneView.From(deck));

        Assert.DoesNotContain("secret-command", json, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-repo", json, StringComparison.Ordinal);
        Assert.DoesNotContain("private signature", json, StringComparison.Ordinal);
        Assert.Contains("\"kind\":\"action\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void The_phone_view_pads_every_page_to_the_grid()
    {
        var deck = DefaultDeck.Create();
        deck.Pages[0].Keys.RemoveRange(9, 3);

        var view = PhoneView.From(deck);

        Assert.Equal(12, view.Pages[0].Keys.Count);
    }

    [Theory]
    [InlineData("192.168.1.8:47800", true)]
    [InlineData("192.168.1.8", true)]
    [InlineData("ibxbit.local:47800", true)]
    [InlineData("IBXBIT.LOCAL:47800", true)]
    [InlineData("localhost:47800", true)]
    [InlineData("[fe80::1]:47800", true)]
    [InlineData("evil.example:47800", false)]
    [InlineData("192.168.1.8:9999", false)]
    [InlineData("other.local:47800", false)]
    [InlineData("", false)]
    [InlineData("a:b:c", false)]
    public void Deck_accepts_only_ip_localhost_and_its_own_local_name(string host, bool allowed)
    {
        Assert.Equal(allowed, RequestGuards.IsAllowedDeckHost(host, 47800, "ibxbit.local"));
    }

    [Theory]
    [InlineData("127.0.0.1:47810", true)]
    [InlineData("localhost:47810", true)]
    [InlineData("[::1]:47810", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("192.168.1.8:47810", false)]
    [InlineData("evil.example:47810", false)]
    public void Editor_accepts_only_loopback_on_its_port(string host, bool allowed)
    {
        Assert.Equal(allowed, RequestGuards.IsAllowedEditorHost(host, 47810));
    }

    [Theory]
    [InlineData("http://192.168.1.8:47800", "192.168.1.8:47800", true)]
    [InlineData("http://evil.example", "192.168.1.8:47800", false)]
    [InlineData(null, "192.168.1.8:47800", false)]
    public void WebSockets_must_be_same_origin(string? origin, string host, bool allowed)
    {
        Assert.Equal(allowed, RequestGuards.IsSameOrigin(origin, host));
    }
}
