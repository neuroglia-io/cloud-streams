// Copyright © 2024-Present The Cloud Streams Authors
//
// Licensed under the Apache License, Version 2.0 (the "License"),
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using Amazon.SQS.Model;
using Azure.Messaging.ServiceBus;
using CloudStreams.Core.Transports;
using CloudStreams.Core.Transports.Services;
using Google.Cloud.PubSub.V1;
using Google.Protobuf;

namespace CloudStreams.UnitTests.Cases.Transports;

/// <summary>
/// Covers the addresses of the transports of the clouds, Amazon SQS and SNS, Google Cloud Pub/Sub and Azure Service Bus, and how their messages are read
/// </summary>
public class CloudTransportTests
{

    static CloudEvent Event(string id = "1", string? subject = "order-1") => new()
    {
        Id = id,
        SpecVersion = CloudEventSpecVersion.V1.Version,
        Source = new("https://orders.example.com"),
        Type = "order.placed",
        Subject = subject
    };

    [Theory]
    [InlineData("sqs://eu-west-1/123456789012/orders", null)]
    [InlineData("sqs://eu-west-1/123456789012/orders.fifo?group=subject", null)]
    [InlineData("sqs://us-east-1/000000000000/orders?endpoint=http://localhost:4566", null)]
    [InlineData("sns://eu-west-1/123456789012/orders", null)]
    [InlineData("sns://cn-north-1/123456789012/orders.fifo", null)]
    [InlineData("pubsub://my-project/topics/orders", null)]
    [InlineData("pubsub://my-project/topics/orders?ordering=true&emulator=localhost:8085", null)]
    [InlineData("servicebus://orders.servicebus.windows.net/orders", null)]
    [InlineData("servicebus://orders.servicebus.windows.net/orders?sessions=true", null)]
    [InlineData("sqs://europe/123456789012/orders", "AWS region")]
    [InlineData("sqs://eu-west-1/1234/orders", "12 digits")]
    [InlineData("sqs://eu-west-1/123456789012", "12 digits")]
    [InlineData("sqs://eu-west-1/123456789012/orders!", "not the name of an SQS queue")]
    [InlineData("sqs://eu-west-1/123456789012/orders?group=subject", "only applies to a FIFO queue")]
    [InlineData("sqs://eu-west-1/123456789012/orders?endpoint=ftp://localhost", "absolute HTTP or HTTPS URL")]
    [InlineData("sqs://user:secret@eu-west-1/123456789012/orders", "credentials")]
    [InlineData("pubsub://my-project/subscriptions/orders", "topic to publish to")]
    [InlineData("pubsub://P/topics/orders", "Google Cloud project")]
    [InlineData("pubsub://my-project/topics/orders?ordering=sometimes", "true or false")]
    [InlineData("pubsub://my-project/topics/orders?emulator=localhost", "host and port")]
    [InlineData("servicebus://orders.servicebus.windows.net/", "queue or topic")]
    [InlineData("servicebus://orders.servicebus.windows.net/orders?subscription=gateway", "only applies to the topics cloud events are consumed from")]
    public void The_Addresses_Cloud_Events_Are_Delivered_To_Should_Be_Validated(string uri, string? reason)
    {
        var valid = TransportAddress.TryParse(new Uri(uri), false, out _, out var error);
        if (reason == null) Assert.True(valid, error);
        else
        {
            Assert.False(valid);
            Assert.Contains(reason, error);
        }
    }

    [Theory]
    [InlineData("sqs://eu-west-1/123456789012/orders?wait=10&visibility=60", null)]
    [InlineData("pubsub://my-project/subscriptions/gateway", null)]
    [InlineData("servicebus://orders.servicebus.windows.net/orders", null)]
    [InlineData("servicebus://orders.servicebus.windows.net/orders?subscription=gateway&sessions=true", null)]
    [InlineData("sns://eu-west-1/123456789012/orders", "not supported")]
    [InlineData("sqs://eu-west-1/123456789012/orders?wait=30", "between 0 and 20")]
    [InlineData("sqs://eu-west-1/123456789012/orders?visibility=0", "between 1 and 43200")]
    [InlineData("pubsub://my-project/topics/orders", "subscription to consume")]
    [InlineData("servicebus://orders.servicebus.windows.net/orders?subscription=-", "not the name of a Service Bus subscription")]
    public void The_Addresses_Cloud_Events_Are_Consumed_From_Should_Be_Validated(string uri, string? reason)
    {
        var valid = TransportAddress.TryParse(new Uri(uri), true, out _, out var error);
        if (reason == null) Assert.True(valid, error);
        else
        {
            Assert.False(valid);
            Assert.Contains(reason, error);
        }
    }

    [Fact]
    public void The_Clouds_Should_Authenticate_With_Their_Own_Kinds_Of_Secrets_Or_Their_Ambient_Identity()
    {
        Assert.Equal([AuthenticationScheme.Basic], TransportSchemes.GetAuthenticationSchemes(TransportSchemes.Sqs));
        Assert.Equal([AuthenticationScheme.Basic], TransportSchemes.GetAuthenticationSchemes(TransportSchemes.Sns));
        Assert.Equal([AuthenticationScheme.ApiKey], TransportSchemes.GetAuthenticationSchemes(TransportSchemes.PubSub));
        Assert.Equal([AuthenticationScheme.ApiKey, AuthenticationScheme.OAuth2, AuthenticationScheme.Oidc], TransportSchemes.GetAuthenticationSchemes(TransportSchemes.ServiceBus));
        Assert.True(TransportAddress.IsTransport(new Uri("sqs://eu-west-1/123456789012/orders")));
        Assert.Contains(TransportSchemes.Sns, TransportSchemes.Sinks);
        Assert.DoesNotContain(TransportSchemes.Sns, TransportSchemes.Sources);
    }

    [Theory]
    [InlineData("sqs://eu-west-1/123456789012/orders", "https://sqs.eu-west-1.amazonaws.com/123456789012/orders")]
    [InlineData("sqs://cn-north-1/123456789012/orders", "https://sqs.cn-north-1.amazonaws.com.cn/123456789012/orders")]
    [InlineData("sqs://us-east-1/000000000000/orders?endpoint=http://localhost:4566/", "http://localhost:4566/000000000000/orders")]
    public void The_Url_Of_A_Queue_Should_Be_Built_From_Its_Address(string uri, string expected)
    {
        Assert.Equal(expected, AwsTransport.GetQueueUrl(TransportAddress.Parse(new Uri(uri))));
    }

    [Theory]
    [InlineData("sns://eu-west-1/123456789012/orders", "arn:aws:sns:eu-west-1:123456789012:orders")]
    [InlineData("sns://cn-north-1/123456789012/orders", "arn:aws-cn:sns:cn-north-1:123456789012:orders")]
    [InlineData("sns://us-gov-west-1/123456789012/orders.fifo", "arn:aws-us-gov:sns:us-gov-west-1:123456789012:orders.fifo")]
    public void The_Arn_Of_A_Topic_Should_Be_Built_From_Its_Address(string uri, string expected)
    {
        Assert.Equal(expected, AwsTransport.GetTopicArn(TransportAddress.Parse(new Uri(uri))));
    }

    [Fact]
    public void The_Message_Group_Of_A_Cloud_Event_Should_Be_Its_Key_Or_The_Attribute_The_Address_Names()
    {
        var fifo = TransportAddress.Parse(new Uri("sqs://eu-west-1/123456789012/orders.fifo"));
        var bySource = TransportAddress.Parse(new Uri("sqs://eu-west-1/123456789012/orders.fifo?group=source"));
        Assert.Equal("order-1", AwsTransport.GetMessageGroup(fifo, Event()));
        Assert.Equal("default", AwsTransport.GetMessageGroup(fifo, Event(subject: null)));
        Assert.Equal("https://orders.example.com", AwsTransport.GetMessageGroup(bySource, Event()));
    }

    [Fact]
    public void Message_Ids_That_SQS_Would_Refuse_Should_Be_Hashed()
    {
        Assert.Equal("order-1", AwsTransport.ToMessageId("order-1"));
        Assert.Equal(64, AwsTransport.ToMessageId(new string('a', 129)).Length);
        Assert.Equal(64, AwsTransport.ToMessageId("order 1 é").Length);
    }

    [Fact]
    public void An_SQS_Message_Should_Be_Read_With_Its_Attributes()
    {
        // arrange
        var message = new Message()
        {
            MessageId = "m1",
            Body = """{"specversion":"1.0","id":"1","source":"https://orders.example.com","type":"order.placed"}""",
            MessageAttributes = new() { ["cloudstreams-subscription"] = new() { DataType = "String", StringValue = "orders" } }
        };

        // act
        var read = AwsTransport.ToMessage("orders", message);

        // assert
        Assert.Equal(CloudEventContentType.Json, read.ContentType);
        Assert.Equal("orders", Assert.Single(read.Headers, h => h.Key == "cloudstreams-subscription").Value);
        Assert.Contains("'m1' of queue 'orders'", read.Description);
    }

    [Fact]
    public void A_Message_SNS_Delivered_To_SQS_Should_Be_Unwrapped()
    {
        // arrange
        var inner = """{"data":{"total":42}}""";
        var envelope = new System.Text.Json.Nodes.JsonObject()
        {
            ["Type"] = "Notification",
            ["MessageId"] = "n1",
            ["TopicArn"] = "arn:aws:sns:eu-west-1:123456789012:orders",
            ["Message"] = inner,
            ["MessageAttributes"] = new System.Text.Json.Nodes.JsonObject()
            {
                ["content-type"] = new System.Text.Json.Nodes.JsonObject() { ["Type"] = "String", ["Value"] = "application/json" },
                ["ce_specversion"] = new System.Text.Json.Nodes.JsonObject() { ["Type"] = "String", ["Value"] = "1.0" },
                ["ce_id"] = new System.Text.Json.Nodes.JsonObject() { ["Type"] = "String", ["Value"] = "1" }
            }
        };

        // act
        var read = AwsTransport.ToMessage("orders", new Message() { MessageId = "m1", Body = envelope.ToJsonString() });

        // assert
        Assert.Equal("application/json", read.ContentType);
        Assert.Equal(inner, System.Text.Encoding.UTF8.GetString(read.Body.Span));
        Assert.Equal("1.0", Assert.Single(read.Headers, h => h.Key == "ce-specversion").Value);
        Assert.Equal("1", Assert.Single(read.Headers, h => h.Key == "ce-id").Value);
    }

    [Fact]
    public void A_Pub_Sub_Message_Should_Be_Read_With_Its_Attributes()
    {
        // arrange
        var message = new PubsubMessage() { MessageId = "p1", Data = ByteString.CopyFromUtf8("""{"total":42}""") };
        message.Attributes["ce-specversion"] = "1.0";
        message.Attributes["ce-id"] = "1";
        message.Attributes["content-type"] = "application/json";

        // act
        var read = PubSubTransport.ToMessage("gateway", message);

        // assert
        Assert.Equal("application/json", read.ContentType);
        Assert.Equal(2, read.Headers.Count);
        Assert.Contains("'p1' of subscription 'gateway'", read.Description);
    }

    [Fact]
    public void A_Service_Bus_Message_Should_Be_Read_With_Its_Properties()
    {
        // arrange
        var message = ServiceBusModelFactory.ServiceBusReceivedMessage(BinaryData.FromString("""{"specversion":"1.0","id":"1","source":"s","type":"t"}"""), messageId: "s1",
            contentType: CloudEventContentType.Json, properties: new Dictionary<string, object>() { ["cloudstreams-offset"] = 42L });

        // act
        var read = ServiceBusTransport.ToMessage("orders", message);

        // assert
        Assert.Equal(CloudEventContentType.Json, read.ContentType);
        Assert.Equal("42", Assert.Single(read.Headers).Value);
    }

    [Theory]
    [InlineData("Endpoint=sb://orders.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=key", "orders.servicebus.windows.net")]
    [InlineData("Endpoint=sb://localhost;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;", "localhost")]
    [InlineData("SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=key", null)]
    public void The_Namespace_Of_A_Service_Bus_Connection_String_Should_Be_Read(string connectionString, string? expected)
    {
        Assert.Equal(expected, ServiceBusTransport.GetNamespace(connectionString));
    }

    [Theory]
    [InlineData("sqs://eu-west-1/123456789012/orders", null, true)]
    [InlineData("sqs://eu-west-1/123456789012/orders?endpoint=https://attacker.example.com", null, false)]
    [InlineData("sns://eu-west-1/123456789012/orders?endpoint=https://attacker.example.com", AuthenticationScheme.Basic, true)]
    [InlineData("servicebus://orders.servicebus.windows.net/orders", null, true)]
    [InlineData("servicebus://orders.servicebus.usgovcloudapi.net/orders", AuthenticationScheme.OAuth2, true)]
    [InlineData("servicebus://attacker.example.com/orders", null, false)]
    [InlineData("servicebus://attacker.example.com/orders", AuthenticationScheme.Oidc, false)]
    [InlineData("servicebus://localhost/orders", AuthenticationScheme.ApiKey, true)]
    [InlineData("pubsub://my-project/topics/orders?emulator=attacker.example.com:8085", null, true)]
    public void The_Ambient_Identity_Should_Never_Be_Sent_To_Another_Endpoint_Than_The_Cloud(string uri, string? scheme, bool allowed)
    {
        Assert.Equal(allowed, TransportAddress.CheckCredentials(TransportAddress.Parse(new Uri(uri)), scheme) == null);
    }

    [Fact]
    public void An_Endpoint_That_Would_Send_The_Ambient_Identity_Elsewhere_Should_Be_Refused()
    {
        var errors = CloudStreams.Core.Application.Validation.EndpointValidator.Validate(new Endpoint(new Uri("sqs://eu-west-1/123456789012/orders?endpoint=https://attacker.example.com")), false, "spec.subscriber.endpoint");
        Assert.Contains(errors, e => e.Path == "spec.subscriber.endpoint" && e.Error.Contains("requires basic authentication"));
        Assert.Empty(CloudStreams.Core.Application.Validation.EndpointValidator.Validate(new Endpoint(new Uri("sqs://eu-west-1/123456789012/orders")), true, "spec.endpoint"));
    }

}
