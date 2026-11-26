using PortalBoxImager.ViewModels;

namespace PortalBoxImager.Tests.ViewModels;

public sealed class PassphraseViewModelTests
{
    [Fact]
    public void Twice_ShortPassphrase_CannotAccept()
    {
        var vm = new PassphraseViewModel("Export location", "Choose one.", twice: true) { Passphrase = "1234567", Repeat = "1234567" };

        Assert.Equal("Use at least 8 characters.", vm.Error);
        Assert.False(vm.CanAccept);
    }

    [Fact]
    public void Twice_Different_CannotAccept()
    {
        var vm = new PassphraseViewModel("Export location", "Choose one.", twice: true) { Passphrase = "12345678", Repeat = "12345679" };

        Assert.Equal("The two passphrases differ.", vm.Error);
        Assert.False(vm.CanAccept);
    }

    [Fact]
    public void Twice_LongAndSame_CanAccept()
    {
        var vm = new PassphraseViewModel("Export location", "Choose one.", twice: true);
        Assert.False(vm.CanAccept);
        Assert.Null(vm.Error);

        vm.Passphrase = "12345678";
        vm.Repeat = "12345678";

        Assert.Null(vm.Error);
        Assert.True(vm.CanAccept);
    }

    [Fact]
    public void Once_AnyPassphrase_CanAccept()
    {
        var vm = new PassphraseViewModel("Import location", "Enter it.", twice: false);
        Assert.False(vm.CanAccept);

        vm.Passphrase = "x";

        Assert.True(vm.CanAccept);
        Assert.Null(vm.Error);
        Assert.False(vm.Twice);
    }

    [Fact]
    public void CanAccept_RaisesChange()
    {
        var vm = new PassphraseViewModel("Import location", "Enter it.", twice: false);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.Passphrase = "x";

        Assert.Contains(nameof(PassphraseViewModel.CanAccept), changed);
        Assert.Contains(nameof(PassphraseViewModel.Error), changed);
    }
}
