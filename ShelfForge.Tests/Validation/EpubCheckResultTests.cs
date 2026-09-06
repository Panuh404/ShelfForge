using ShelfForge.Validation.EpubCheck;

namespace ShelfForge.Tests.Validation
{
    public sealed class EpubCheckResultTests
    {
        [Fact]
        public void IsValid_WhenCompletedWithoutMessages_ReturnsTrue()
        {
            var result = new EpubCheckResult
            {
                FilePath = "book.epub",
                Completed = true
            };
            
            Assert.True(result.IsValid);
        }

        [Fact]
        public void IsValid_WhenWarningExistsAndFailOnWarningsIsFalse_ReturnsTrue()
        {
            var result = new EpubCheckResult
            {
                FilePath = "book.epub",
                Completed = true,
                FailOnWarnings = false
            };
            result.Messages.Add(new EpubCheckMessage
            {
                Severity = "WARNING",
                Message = "Example warning."
            });

            Assert.True(result.HasWarnings);
            Assert.False(result.HasErrors);
            Assert.True(result.IsValid);
        }

        [Fact]
        public void IsValid_WhenWarningExistsAndFailOnWarningsIsTrue_ReturnsFalse()
        {
            var result = new EpubCheckResult
            {
                FilePath = "book.epub",
                Completed = true,
                FailOnWarnings = true
            };
            result.Messages.Add(new EpubCheckMessage
            {
                Severity = "WARNING",
                Message = "Example warning."
            });

            Assert.True(result.HasWarnings);
            Assert.False(result.HasErrors);
            Assert.False(result.IsValid);
        }

        [Fact]
        public void IsValid_WhenErrorExists_ReturnsFalse()
        {
            var result = new EpubCheckResult
            {
                FilePath = "book.epub",
                Completed = true
            };
            result.Messages.Add(new EpubCheckMessage
            {
                Severity = "ERROR",
                Message = "Example error."
            });

            Assert.True(result.HasErrors);
            Assert.False(result.IsValid);
        }

        [Fact]
        public void IsValid_WhenValidationDidNotComplete_ReturnsFalse()
        {
            var result = new EpubCheckResult
            {
                FilePath = "book.epub",
                Completed = false
            };

            Assert.False(result.IsValid);
        }
    }
}