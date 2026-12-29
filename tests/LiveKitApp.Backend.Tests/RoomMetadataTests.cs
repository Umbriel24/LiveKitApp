using LiveKitApp.Backend.Contracts;

namespace LiveKitApp.Backend.Tests;

public class RoomMetadataTests {
    [Fact]
    public void Il_nome_salvato_viene_riletto() {
        var json = new RoomMetadata("Visore A").ToJson();

        Assert.Equal("Visore A", RoomMetadata.ReadDisplayName(json, fallback: "guid"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"displayName":"  "}""")]
    [InlineData("""{"displayName":42}""")]
    [InlineData("non è json")]
    public void Senza_un_nome_valido_si_usa_il_fallback(string? metadata) {
        Assert.Equal("guid", RoomMetadata.ReadDisplayName(metadata, fallback: "guid"));
    }
}
