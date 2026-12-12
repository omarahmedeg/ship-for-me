using ShipForMe.BuildingBlocks.Common;

namespace ShipForMe.UnitTests.Common;

public class ContactInfoDetectorTests
{
    [Theory]
    [InlineData("reach me at john.doe@gmail.com", LeakKind.Email)]
    [InlineData("john dot doe at gmail dot com", LeakKind.None)] // spelled out words are out of scope
    [InlineData("john(at)gmail(dot)com", LeakKind.Email)]
    [InlineData("call me 0101 234 5678", LeakKind.Phone)]
    [InlineData("+20 100-123-4567", LeakKind.Phone)]
    [InlineData("٠١٠١٢٣٤٥٦٧٨", LeakKind.Phone)]
    [InlineData("0 1 0 1 2 3 4 5 6 7 8", LeakKind.Phone)]
    [InlineData("check https://example.org/me", LeakKind.Link)]
    [InlineData("www.shop.example", LeakKind.Link)]
    [InlineData("my site is shop.com", LeakKind.Link)]
    [InlineData("add me on WhatsApp", LeakKind.OffPlatform)]
    [InlineData("كلمني على واتساب", LeakKind.OffPlatform)]
    [InlineData("send via Western Union", LeakKind.PaymentDetails)]
    [InlineData("حولي على فودافون كاش", LeakKind.PaymentDetails)]
    public void Detects_attempts_to_leave_the_platform(string text, LeakKind expected)
    {
        ContactInfoDetector.Inspect(text).Kind.ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Hi, I land on Friday at 6pm. Can you buy the 2 kg item?")]
    [InlineData("The order number is 12345")]
    [InlineData("Weight is 1.5 kg and price 120 USD")]
    [InlineData("هل يمكنك شراء القطعة يوم الخميس؟")]
    public void Normal_conversation_is_clean(string? text)
    {
        ContactInfoDetector.Inspect(text).IsLeak.ShouldBeFalse();
    }

    [Fact]
    public void Arabic_indic_digits_are_normalised()
    {
        ContactInfoDetector.NormalizeDigits("٠١٢٣٤٥٦٧٨٩ ۰۱۲").ShouldBe("0123456789 012");
    }
}
