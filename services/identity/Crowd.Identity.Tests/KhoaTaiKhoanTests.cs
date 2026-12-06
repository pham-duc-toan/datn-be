using System;
using System.Collections.Generic;
using Crowd.Identity.Api.Entities;
using Crowd.Identity.Api.Exceptions;

namespace Crowd.Identity.Tests
{
    public sealed class KhoaTaiKhoanTests
    {
        [Fact]
        public void Khoa_mo_khoa_idempotent()
        {
            User u = User.Tao("a@b.com", "A", new List<string> { "labeler" }, DateTimeOffset.UtcNow);

            Assert.True(u.Khoa("Spam", DateTimeOffset.UtcNow));
            Assert.Equal(UserStatus.Blocked, u.Status);
            Assert.Equal("Spam", u.BlockedReason);
            Assert.False(u.Khoa("Lan hai", DateTimeOffset.UtcNow));

            Assert.True(u.MoKhoa());
            Assert.Equal(UserStatus.Active, u.Status);
            Assert.Null(u.BlockedReason);
            Assert.False(u.MoKhoa());
        }
    }
}
