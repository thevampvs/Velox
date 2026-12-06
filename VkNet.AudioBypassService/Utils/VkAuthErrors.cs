using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using VkNet.AudioBypassService.Exceptions;
using VkNet.Exception;
using VkNet.Model;

namespace VkNet.AudioBypassService.Utils
{
	public static class VkAuthErrors
	{
		/// <summary>
		/// Выбрасывает ошибку, если есть в json.
		/// </summary>
		/// <param name="json"> JSON. </param>
		/// <exception cref="VkApiException">
		/// Неправильные данные JSON.
		/// </exception>
		public static void IfErrorThrowException(string json)
		{
			if (string.IsNullOrWhiteSpace(json)) return;

			JObject obj;

			try
			{
				obj = JObject.Parse(json);
			}
			catch (JsonReaderException ex)
			{
				throw new VkApiException("Wrong json data from VK auth.", ex);
			}

			IfErrorThrowException(obj);
		}
		
		/// <summary>
		/// Выбрасывает ошибку, если есть в json.
		/// </summary>
		/// <param name="json"> JSON. </param>
		/// <exception cref="VkApiException">
		/// Неправильные данные JSON.
		/// </exception>
		public static void IfErrorThrowException(JObject json)
		{
			if (json == null) return;

			var error = json["error"];

			if (error != null && error.Type != JTokenType.Null)
			{
				if (error.Type == JTokenType.String)
				{
					var vkAuthError = json.ToObject<VkAuthError>();
					if (vkAuthError != null)
					{
						throw VkAuthErrorFactory.Create(vkAuthError);
					}
					throw new VkApiException(error.ToString());
				}
				else if (error.Type == JTokenType.Object)
				{
					var errorObj = (JObject)error;
					var errorCode = errorObj["error_code"]?.Value<int>() ?? 0;
					var errorMsg = errorObj["error_msg"]?.Value<string>() ?? errorObj.ToString();

					if (errorCode == 14) // Captcha needed
					{
						var captchaSid = errorObj["captcha_sid"]?.Value<long>() ?? 0;
						var captchaImg = errorObj["captcha_img"]?.Value<string>();
						throw new CaptchaNeededException(new VkError
						{
							CaptchaImg = !string.IsNullOrEmpty(captchaImg) ? new Uri(captchaImg) : null,
							CaptchaSid = (ulong)captchaSid,
							ErrorMessage = errorMsg
						});
					}

					throw new VkApiException($"[{errorCode}] {errorMsg}");
				}
				else
				{
					throw new VkApiException(error.ToString());
				}
			}

			var errorDesc = json["error_description"]?.Value<string>();
			var errorType = json["error_type"]?.Value<string>();
			if (!string.IsNullOrEmpty(errorDesc) || !string.IsNullOrEmpty(errorType))
			{
				throw new VkAuthException(new VkAuthError
				{
					Error = errorType ?? "auth_error",
					ErrorType = errorType,
					ErrorDescription = errorDesc ?? errorType
				});
			}
		}
	}
}