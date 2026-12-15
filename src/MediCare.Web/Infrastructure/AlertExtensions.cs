using MediCare.Services.Contracts.Common;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace MediCare.Web.Infrastructure;

// Owner: Ashraf. One-shot alerts shown by Views/Shared/_Alerts.cshtml after a redirect (POST-redirect-GET).
public static class AlertExtensions
{
    public const string SuccessKey = "Alert.Success";
    public const string ErrorKey = "Alert.Error";

    public static void Success(this ITempDataDictionary t, string message) => t[SuccessKey] = message;
    public static void Error(this ITempDataDictionary t, string message) => t[ErrorKey] = message;
    public static void Error(this ITempDataDictionary t, ServiceResult result) => t[ErrorKey] = ErrorMessages.For(result);
}
