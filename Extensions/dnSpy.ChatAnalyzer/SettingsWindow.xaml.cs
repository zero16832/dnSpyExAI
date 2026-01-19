// Copyright (c) 2011 AlphaSierraPapa for the SharpDevelop Team
// 
// Permission is hereby granted, free of charge, to any person obtaining a copy of this
// software and associated documentation files (the "Software"), to deal in the Software
// without restriction, including without limitation the rights to use, copy, modify, merge,
// publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
// to whom the Software is furnished to do so, subject to the following conditions:
// 
// The above copyright notice and this permission notice shall be included in all copies or
// substantial portions of the Software.
// 
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
// INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
// PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
// FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
// OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
// DEALINGS IN THE SOFTWARE.

using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Newtonsoft.Json;

namespace dnSpy.ChatAnalyzer {
	public partial class SettingsWindow : Window {
		readonly IChatAnalyzerSettings settings;
		string activeProvider;
		bool isLoadingProvider;
		
		public SettingsWindow(IChatAnalyzerSettings settings) {
			InitializeComponent();
			this.settings = settings;
			
			// Set dark theme
			this.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(20, 20, 20));
			this.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 220, 220));
			
			LoadSettings();
			
			OkButton.Click += OkButton_Click;
			CancelButton.Click += CancelButton_Click;
			TestButton.Click += TestButton_Click;
			ProviderComboBox.SelectionChanged += ProviderComboBox_SelectionChanged;
		}

		void LoadSettings() {
			isLoadingProvider = true;
			ProviderComboBox.Text = settings.Provider;
			activeProvider = settings.Provider;
			LoadProviderSettings(activeProvider);
			MaxTokensTextBox.Text = settings.MaxTokens.ToString();
			TemperatureTextBox.Text = settings.Temperature.ToString();
			isLoadingProvider = false;
		}

		void SaveSettings() {
			settings.Provider = ProviderComboBox.Text;
			SaveProviderSettings(settings.Provider);
			
			if (int.TryParse(MaxTokensTextBox.Text, out var maxTokens)) {
				settings.MaxTokens = maxTokens;
			}
			
			if (double.TryParse(TemperatureTextBox.Text, out var temperature)) {
				settings.Temperature = temperature;
			}
		}

		void SaveProviderSettings(string provider) {
			switch (provider) {
			case "Claude":
				settings.ClaudeApiKey = ApiKeyPasswordBox.Password;
				settings.ClaudeModel = ModelComboBox.Text;
				break;
			case "Gemini":
				settings.GeminiApiKey = ApiKeyPasswordBox.Password;
				settings.GeminiModel = ModelComboBox.Text;
				break;
			default:
				settings.OpenAIApiKey = ApiKeyPasswordBox.Password;
				settings.OpenAIModel = ModelComboBox.Text;
				break;
			}
		}

		void LoadProviderSettings(string provider) {
			switch (provider) {
			case "Claude":
				ApiKeyPasswordBox.Password = settings.ClaudeApiKey;
				ModelComboBox.Text = settings.ClaudeModel;
				break;
			case "Gemini":
				ApiKeyPasswordBox.Password = settings.GeminiApiKey;
				ModelComboBox.Text = settings.GeminiModel;
				break;
			default:
				ApiKeyPasswordBox.Password = settings.OpenAIApiKey;
				ModelComboBox.Text = settings.OpenAIModel;
				break;
			}
		}

		void ProviderComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) {
			if (isLoadingProvider) {
				return;
			}

			var newProvider = ProviderComboBox.Text;
			if (!string.IsNullOrWhiteSpace(activeProvider)) {
				SaveProviderSettings(activeProvider);
			}

			LoadProviderSettings(newProvider);
			activeProvider = newProvider;
		}

		async void TestButton_Click(object sender, RoutedEventArgs e) {
			try {
				TestButton.IsEnabled = false;
				TestButton.Content = "Testing...";
				
				var apiKey = ApiKeyPasswordBox.Password;
				if (string.IsNullOrWhiteSpace(apiKey)) {
					MessageBox.Show("Please enter an API key first.", "Test Connection", MessageBoxButton.OK, MessageBoxImage.Warning);
					return;
				}

				using var client = new HttpClient();

				var responseResult = await TestProviderConnectionAsync(client, ProviderComboBox.Text, apiKey, ModelComboBox.Text);

				if (responseResult.IsSuccess) {
					MessageBox.Show($"Connection successful!\n\nProvider: {ProviderComboBox.Text}\nModel: {ModelComboBox.Text}\nResponse: {responseResult.Message}", 
						"Test Connection", MessageBoxButton.OK, MessageBoxImage.Information);
				} else {
					MessageBox.Show($"Connection failed: {responseResult.Message}", 
						"Test Connection", MessageBoxButton.OK, MessageBoxImage.Error);
				}
			}
			catch (Exception ex) {
				MessageBox.Show($"Connection failed: {ex.Message}", "Test Connection", MessageBoxButton.OK, MessageBoxImage.Error);
			}
			finally {
				TestButton.IsEnabled = true;
				TestButton.Content = "Test Connection";
			}
		}

		void OkButton_Click(object sender, RoutedEventArgs e) {
			SaveSettings();
			DialogResult = true;
		}

		void CancelButton_Click(object sender, RoutedEventArgs e) {
			DialogResult = false;
		}

		async Task<TestResult> TestProviderConnectionAsync(HttpClient client, string provider, string apiKey, string model) {
			switch (provider) {
			case "Claude":
				return await TestClaudeAsync(client, apiKey, model);
			case "Gemini":
				return await TestGeminiAsync(client, apiKey, model);
			default:
				return await TestOpenAIAsync(client, apiKey, model);
			}
		}

		static async Task<TestResult> TestOpenAIAsync(HttpClient client, string apiKey, string model) {
			var useResponses = UseOpenAIResponses(model);
			object requestBody;
			string endpoint;

			if (useResponses) {
				requestBody = new {
					model,
					input = "Test connection - please respond with 'Connection successful!'",
					reasoning = new {
						effort = "minimal"
					},
					text = new {
						verbosity = "low"
					}
				};
				endpoint = "https://api.openai.com/v1/responses";
			} else {
				requestBody = new {
					model,
					messages = new[] {
						new {
							role = "user",
							content = "Test connection - please respond with 'Connection successful!'"
						}
					},
					max_tokens = 64,
					temperature = 0.2
				};
				endpoint = "https://api.openai.com/v1/chat/completions";
			}

			var responseText = await SendJsonAsync(client, endpoint, apiKey, requestBody);
			return ParseOpenAITestResponse(responseText, useResponses);
		}

		static async Task<TestResult> TestClaudeAsync(HttpClient client, string apiKey, string model) {
			var requestBody = new {
				model,
				max_tokens = 128,
				temperature = 0.2,
				system = "You are a helpful assistant.",
				messages = new[] {
					new {
						role = "user",
						content = "Test connection - please respond with 'Connection successful!'"
					}
				}
			};

			client.DefaultRequestHeaders.Clear();
			client.DefaultRequestHeaders.Add("x-api-key", apiKey);
			client.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");

			var response = await SendJsonAsync(client, "https://api.anthropic.com/v1/messages", requestBody);
			return ParseClaudeTestResponse(response);
		}

		static async Task<TestResult> TestGeminiAsync(HttpClient client, string apiKey, string model) {
			var requestBody = new {
				contents = new[] {
					new {
						role = "user",
						parts = new[] {
							new {
								text = "Test connection - please respond with 'Connection successful!'"
							}
						}
					}
				},
				generationConfig = new {
					maxOutputTokens = 128,
					temperature = 0.2
				}
			};

			var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={apiKey}";
			var response = await SendJsonAsync(client, endpoint, requestBody);
			return ParseGeminiTestResponse(response);
		}

		static async Task<string> SendJsonAsync(HttpClient client, string endpoint, string apiKey, object requestBody) {
			client.DefaultRequestHeaders.Clear();
			client.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");
			var json = JsonConvert.SerializeObject(requestBody);
			var content = new StringContent(json, Encoding.UTF8, "application/json");
			var response = await client.PostAsync(endpoint, content);
			return await response.Content.ReadAsStringAsync();
		}

		static async Task<string> SendJsonAsync(HttpClient client, string endpoint, object requestBody) {
			var json = JsonConvert.SerializeObject(requestBody);
			var content = new StringContent(json, Encoding.UTF8, "application/json");
			var response = await client.PostAsync(endpoint, content);
			return await response.Content.ReadAsStringAsync();
		}

		static TestResult ParseOpenAITestResponse(string responseText, bool useResponses) {
			try {
				if (useResponses) {
					var responseData = JsonConvert.DeserializeObject<OpenAIResponsesTestResponse>(responseText);
					var text = responseData?.Output?
						.SelectMany(item => item.Content ?? Array.Empty<OpenAIResponsesContent>())
						.FirstOrDefault(content => content.Type == "output_text")?.Text;
					if (!string.IsNullOrWhiteSpace(text)) {
						return TestResult.Success(text);
					}
				} else {
					var responseData = JsonConvert.DeserializeObject<OpenAIChatTestResponse>(responseText);
					var text = responseData?.Choices?[0]?.Message?.Content;
					if (!string.IsNullOrWhiteSpace(text)) {
						return TestResult.Success(text);
					}
				}
			}
			catch (JsonException) {
				// fall through to error
			}

			var error = TryParseError(responseText);
			return TestResult.Fail(error ?? responseText);
		}

		static TestResult ParseClaudeTestResponse(string responseText) {
			try {
				var responseData = JsonConvert.DeserializeObject<ClaudeTestResponse>(responseText);
				var text = responseData?.Content?.FirstOrDefault(item => item.Type == "text")?.Text;
				if (!string.IsNullOrWhiteSpace(text)) {
					return TestResult.Success(text);
				}
			}
			catch (JsonException) {
				// fall through
			}

			var error = TryParseError(responseText);
			return TestResult.Fail(error ?? responseText);
		}

		static TestResult ParseGeminiTestResponse(string responseText) {
			try {
				var responseData = JsonConvert.DeserializeObject<GeminiTestResponse>(responseText);
				var text = responseData?.Candidates?
					.FirstOrDefault()?
					.Content?.Parts?
					.FirstOrDefault()?.Text;
				if (!string.IsNullOrWhiteSpace(text)) {
					return TestResult.Success(text);
				}
			}
			catch (JsonException) {
				// fall through
			}

			var error = TryParseError(responseText);
			return TestResult.Fail(error ?? responseText);
		}

		static string TryParseError(string responseText) {
			try {
				var errorData = JsonConvert.DeserializeObject<TestErrorResponse>(responseText);
				return errorData?.Error?.Message;
			}
			catch (JsonException) {
				return null;
			}
		}

		static bool UseOpenAIResponses(string model) {
			if (string.IsNullOrWhiteSpace(model)) {
				return true;
			}

			return model.StartsWith("gpt-5", StringComparison.OrdinalIgnoreCase)
				|| model.StartsWith("gpt-4o", StringComparison.OrdinalIgnoreCase)
				|| model.StartsWith("gpt-4.1", StringComparison.OrdinalIgnoreCase);
		}
	}

	// Response classes for test connection
	public class OpenAIResponsesTestResponse {
		[JsonProperty("output")]
		public OpenAIResponsesOutput[] Output { get; set; }
	}

	public class OpenAIResponsesOutput {
		[JsonProperty("content")]
		public OpenAIResponsesContent[] Content { get; set; }
	}

	public class OpenAIResponsesContent {
		[JsonProperty("type")]
		public string Type { get; set; }

		[JsonProperty("text")]
		public string Text { get; set; }
	}

	public class OpenAIChatTestResponse {
		[JsonProperty("choices")]
		public OpenAIChatChoice[] Choices { get; set; }
	}

	public class OpenAIChatChoice {
		[JsonProperty("message")]
		public OpenAIChatMessage Message { get; set; }
	}

	public class OpenAIChatMessage {
		[JsonProperty("content")]
		public string Content { get; set; }
	}

	public class ClaudeTestResponse {
		[JsonProperty("content")]
		public ClaudeContent[] Content { get; set; }
	}

	public class ClaudeContent {
		[JsonProperty("type")]
		public string Type { get; set; }

		[JsonProperty("text")]
		public string Text { get; set; }
	}

	public class GeminiTestResponse {
		[JsonProperty("candidates")]
		public GeminiCandidate[] Candidates { get; set; }
	}

	public class GeminiCandidate {
		[JsonProperty("content")]
		public GeminiContent Content { get; set; }
	}

	public class GeminiContent {
		[JsonProperty("parts")]
		public GeminiPart[] Parts { get; set; }
	}

	public class GeminiPart {
		[JsonProperty("text")]
		public string Text { get; set; }
	}

	public class TestErrorResponse {
		[JsonProperty("error")]
		public TestErrorDetail Error { get; set; }
	}

	public class TestErrorDetail {
		[JsonProperty("message")]
		public string Message { get; set; }
	}

	public class TestResult {
		public bool IsSuccess { get; }
		public string Message { get; }

		TestResult(bool isSuccess, string message) {
			IsSuccess = isSuccess;
			Message = message;
		}

		public static TestResult Success(string message) => new TestResult(true, message);
		public static TestResult Fail(string message) => new TestResult(false, message);
	}
}
