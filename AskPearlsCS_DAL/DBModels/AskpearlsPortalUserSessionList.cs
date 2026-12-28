using System;
using System.Collections.Generic;

namespace AskPearlsCS_DAL.DBModels;

public partial class AskpearlsPortalUserSessionList
{
    public long UsessionId { get; set; }

    public Guid RowViewTokenId { get; set; }

    public string? RowDataTokenId { get; set; }

    public string? DatabaseServerTokenId { get; set; }

    public string? DeviceGlobalId { get; set; }

    public string? PlatformOsid { get; set; }

    public string? AccountType { get; set; }

    public string? SessionTokenId { get; set; }

    public string? UserSessionTokenId { get; set; }

    public string? OwnerUserSessionTokenId { get; set; }

    public string? OwnerUserTokenId { get; set; }

    public string? OwnerMobileNumberTokenId { get; set; }

    public string? UserId { get; set; }

    public string? MobileNumberId { get; set; }

    public string? GuestId { get; set; }

    public string? GuestGuidtoknId { get; set; }

    public string? GuestUserSessionTokenId { get; set; }

    public string? GuestUserTokenId { get; set; }

    public string? GuestMobileNumberTokenId { get; set; }

    public string? UserBrowserCode { get; set; }

    public string? UserBrowserType { get; set; }

    public string? UserBrowserName { get; set; }

    public string? UserBrowserTitle { get; set; }

    public string? UserBrowserVersion { get; set; }

    public string? UserBrowserInfo { get; set; }

    public DateTime? UserDateTimeNow { get; set; }

    public string? UserIp { get; set; }

    public string? UserType { get; set; }

    public bool? IsGuest { get; set; }

    public string? LoginLocationCountryName { get; set; }

    public string? LoginLocationCountryCode { get; set; }

    public string? LoginLocationRegionName { get; set; }

    public string? LoginUserIp { get; set; }

    public string? BrowserInfo { get; set; }

    public string? BrowserIp { get; set; }

    public string? BrowserTimeFrame { get; set; }

    public string? BrowserUserAgent { get; set; }

    public string? BrowserLanguage { get; set; }

    public string? BrowserPlatform { get; set; }

    public string? BrowserTimezone { get; set; }

    public string? BrowserScreenWidth { get; set; }

    public string? BrowserScreenHeight { get; set; }

    public string? UserLogStartDay { get; set; }

    public string? UserLogStartDayName { get; set; }

    public string? UserLogStartDayText { get; set; }

    public string? UserLogStartMonth { get; set; }

    public string? UserLogStartMonthName { get; set; }

    public string? UserLogStartMonthText { get; set; }

    public string? UserLogStartYear { get; set; }

    public string? UserLogStartDateText { get; set; }

    public string? UserLogStartTimeText { get; set; }

    public string? UserLogStartDateTimeText { get; set; }

    public string? UserLogStartHour { get; set; }

    public string? UserLogStartHourText { get; set; }

    public string? UserLogStartMinute { get; set; }

    public string? UserLogStartMinuteText { get; set; }

    public string? UserLogStartTimeZone { get; set; }

    public string? UserLogStartTimeZoneText { get; set; }

    public string? UserLogStartDateTimeCalendar { get; set; }

    public DateTime? UserLogStartDateTimeCalendarValue { get; set; }

    public string? UserLogStartDateTimeCalendarText { get; set; }

    public string? UserCountryCode { get; set; }

    public string? UserCountry { get; set; }

    public string? UserCountryName { get; set; }

    public string? UserProvince { get; set; }

    public string? UserState { get; set; }

    public string? UserCity { get; set; }

    public string? UserLoginStatus { get; set; }

    public string? UserMoodStatus { get; set; }

    public string? LoginDay { get; set; }

    public string? LoginMonth { get; set; }

    public string? LoginYear { get; set; }

    public DateTime? LoginDate { get; set; }

    public string? LogoutDay { get; set; }

    public string? LogoutMonth { get; set; }

    public string? LogoutYear { get; set; }

    public DateTime? LogoutDate { get; set; }

    public bool? IsActive { get; set; }

    public bool? IsVisible { get; set; }

    public DateTime? CreatedAtUtc { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public int? UploadDay { get; set; }

    public int? UploadMonth { get; set; }

    public int? UploadYear { get; set; }

    public DateTime? UploadDate { get; set; }
}
