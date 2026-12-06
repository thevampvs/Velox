using System;
using Newtonsoft.Json;
using VkNet.Utils;

namespace VkNet.Model.Attachments
{
	/// <summary>
	/// Аудиопоток (форматы flac, aac, mp3, dash, hls_range, hls_ts и др.)
	/// </summary>
	[Serializable]
	public class AudioStream
	{
		/// <summary>
		/// Тип потока (например, "flac", "aac", "mp3", "dash", "hls_range", "hls_ts")
		/// </summary>
		[JsonProperty("type")]
		public string Type { get; set; }

		/// <summary>
		/// Основной URL аудиопотока
		/// </summary>
		[JsonProperty("url")]
		public Uri Url { get; set; }

		/// <summary>
		/// Резервный URL аудиопотока
		/// </summary>
		[JsonProperty("fallback_url")]
		public Uri FallbackUrl { get; set; }

		#region Методы

		/// <summary>
		/// Разобрать из json.
		/// </summary>
		/// <param name="response"> Ответ сервера. </param>
		/// <returns> </returns>
		public static AudioStream FromJson(VkResponse response)
		{
			if (response == null)
			{
				return null;
			}

			return new AudioStream
			{
				Type = response["type"],
				Url = response["url"],
				FallbackUrl = response["fallback_url"]
			};
		}

		/// <summary>
		/// Преобразование класса <see cref="AudioStream" /> в <see cref="VkParameters" />
		/// </summary>
		/// <param name="response"> Ответ сервера. </param>
		/// <returns>Результат преобразования в <see cref="AudioStream" /></returns>
		public static implicit operator AudioStream(VkResponse response)
		{
			if (response == null)
			{
				return null;
			}

			return response.HasToken()
				? FromJson(response)
				: null;
		}

		#endregion
	}
}
