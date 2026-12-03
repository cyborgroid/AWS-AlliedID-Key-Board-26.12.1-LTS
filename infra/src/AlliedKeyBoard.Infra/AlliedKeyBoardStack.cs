using Amazon.CDK;
using Amazon.CDK.AWS.CloudWatch;
using Amazon.CDK.AWS.DynamoDB;
using Amazon.CDK.AWS.IAM;
using Amazon.CDK.AWS.S3;
using Constructs;
using Attribute = Amazon.CDK.AWS.DynamoDB.Attribute;

namespace AlliedKeyBoard.Infra;

/// <summary>
/// AWS Allied Key Board 인프라
///  - S3: 레이아웃 저장(layouts/, 버전 관리) · 빌드 산출물(releases/)
///  - DynamoDB: 키보드 검사 결과 (KeyboardId + TestedAt, 스테이션별 GSI)
///  - IAM: 앱 사용자용 최소 권한 관리형 정책 + 운영자 그룹
///  - CloudWatch: 검사 지표 대시보드
/// 데이터 리소스는 스택을 지워도 남도록 RETAIN.
/// </summary>
public sealed class AlliedKeyBoardStack : Stack
{
    public const string DefaultStackName = "AWSAlliedKeyBoard";
    public const string MetricsNamespace = "AWSAlliedKeyBoard";

    public AlliedKeyBoardStack(Construct scope, string id, IStackProps props) : base(scope, id, props)
    {
        /* ---------- S3 ---------- */
        var bucket = new Bucket(this, "LayoutsBucket", new BucketProps
        {
            Versioned = true,
            Encryption = BucketEncryption.S3_MANAGED,
            BlockPublicAccess = BlockPublicAccess.BLOCK_ALL,
            ObjectOwnership = ObjectOwnership.BUCKET_OWNER_ENFORCED,
            EnforceSSL = true,
            RemovalPolicy = RemovalPolicy.RETAIN,
            LifecycleRules =
            [
                new LifecycleRule
                {
                    Id = "KeepRecentLayoutVersions", Prefix = "layouts/",
                    NoncurrentVersionExpiration = Duration.Days(180), NoncurrentVersionsToRetain = 10,
                },
                new LifecycleRule
                {
                    Id = "ExpireOldReleases", Prefix = "releases/",
                    Expiration = Duration.Days(365), NoncurrentVersionExpiration = Duration.Days(30),
                },
            ],
        });

        /* ---------- DynamoDB ---------- */
        var table = new Table(this, "TestResultsTable", new TableProps
        {
            PartitionKey = new Attribute { Name = "KeyboardId", Type = AttributeType.STRING },
            SortKey = new Attribute { Name = "TestedAt", Type = AttributeType.STRING },
            BillingMode = BillingMode.PAY_PER_REQUEST,
            Encryption = TableEncryption.AWS_MANAGED,
            PointInTimeRecoverySpecification = new PointInTimeRecoverySpecification { PointInTimeRecoveryEnabled = true },
            DeletionProtection = true,
            RemovalPolicy = RemovalPolicy.RETAIN,
        });
        table.AddGlobalSecondaryIndex(new GlobalSecondaryIndexProps
        {
            IndexName = "ByStation",
            PartitionKey = new Attribute { Name = "StationId", Type = AttributeType.STRING },
            SortKey = new Attribute { Name = "TestedAt", Type = AttributeType.STRING },
            ProjectionType = ProjectionType.ALL,
        });

        /* ---------- IAM: 앱 사용자 최소 권한 ---------- */
        var policy = new ManagedPolicy(this, "AppUserPolicy", new ManagedPolicyProps
        {
            Description = "AWS Allied Key Board app: layouts in S3, test results in DynamoDB, metrics in CloudWatch",
            Statements =
            [
                new PolicyStatement(new PolicyStatementProps
                {
                    Sid = "ListLayouts",
                    Actions = ["s3:ListBucket"],
                    Resources = [bucket.BucketArn],
                    Conditions = new Dictionary<string, object>
                    {
                        ["StringLike"] = new Dictionary<string, object> { ["s3:prefix"] = new[] { "layouts/", "layouts/*" } },
                    },
                }),
                new PolicyStatement(new PolicyStatementProps
                {
                    Sid = "ReadWriteLayouts",
                    Actions = ["s3:GetObject", "s3:PutObject"],
                    Resources = [bucket.ArnForObjects("layouts/*")],
                }),
                new PolicyStatement(new PolicyStatementProps
                {
                    Sid = "TestResults",
                    Actions = ["dynamodb:PutItem", "dynamodb:Query", "dynamodb:GetItem"],
                    Resources = [table.TableArn, $"{table.TableArn}/index/*"],
                }),
                new PolicyStatement(new PolicyStatementProps
                {
                    Sid = "Metrics",
                    Actions = ["cloudwatch:PutMetricData"],
                    Resources = ["*"],
                    Conditions = new Dictionary<string, object>
                    {
                        ["StringEquals"] = new Dictionary<string, object> { ["cloudwatch:namespace"] = MetricsNamespace },
                    },
                }),
            ],
        });
        var operators = new Group(this, "Operators", new GroupProps { ManagedPolicies = [policy] });

        /* ---------- CloudWatch 대시보드 ---------- */
        IMetric Search(string metric, string stat, string label) => new MathExpression(new MathExpressionProps
        {
            Expression = $"SUM(SEARCH('{{{MetricsNamespace},StationId}} MetricName=\"{metric}\"', '{stat}', 3600))",
            Label = label,
            Period = Duration.Hours(1),
            UsingMetrics = new Dictionary<string, IMetric>(),
        });
        IMetric PerStation(string metric, string stat) => new MathExpression(new MathExpressionProps
        {
            Expression = $"SEARCH('{{{MetricsNamespace},StationId}} MetricName=\"{metric}\"', '{stat}', 3600)",
            Label = "",
            Period = Duration.Hours(1),
            UsingMetrics = new Dictionary<string, IMetric>(),
        });

        var dashboard = new Dashboard(this, "Dashboard", new DashboardProps
        {
            DashboardName = "AWSAlliedKeyBoard",
            DefaultInterval = Duration.Days(7),
        });
        dashboard.AddWidgets(
            new TextWidget(new TextWidgetProps
            {
                Markdown = "# AWS Allied Key Board 26.12.1 LTS\n키보드 검사 지표 (앱의 \"검사 결과 기록\"이 보낸 값)",
                Width = 24, Height = 2,
            }));
        dashboard.AddWidgets(
            new GraphWidget(new GraphWidgetProps
            {
                Title = "검사 수 / 불합격 (전체)", Width = 12,
                Left = [Search("TestsRun", "Sum", "검사"), Search("TestsFailed", "Sum", "불합격")],
            }),
            new GraphWidget(new GraphWidgetProps
            {
                Title = "채터링 · 미입력 키 (전체)", Width = 12,
                Left = [Search("ChatterCount", "Sum", "채터링"), Search("UntestedKeys", "Sum", "미입력 키")],
            }));
        dashboard.AddWidgets(
            new GraphWidget(new GraphWidgetProps { Title = "스테이션별 검사 수", Width = 12, Left = [PerStation("TestsRun", "Sum")] }),
            new GraphWidget(new GraphWidgetProps { Title = "스테이션별 최대 롤오버", Width = 12, Left = [PerStation("MaxRollover", "Maximum")] }));

        /* ---------- 출력 (앱이 infra/cdk-outputs.json 으로 읽음) ---------- */
        _ = new CfnOutput(this, "LayoutsBucketName", new CfnOutputProps { Value = bucket.BucketName });
        _ = new CfnOutput(this, "TestResultsTableName", new CfnOutputProps { Value = table.TableName });
        _ = new CfnOutput(this, "Region", new CfnOutputProps { Value = Region });
        _ = new CfnOutput(this, "MetricsNamespace", new CfnOutputProps { Value = MetricsNamespace });
        _ = new CfnOutput(this, "AppUserPolicyArn", new CfnOutputProps { Value = policy.ManagedPolicyArn });
        _ = new CfnOutput(this, "OperatorsGroupName", new CfnOutputProps { Value = operators.GroupName });
        _ = new CfnOutput(this, "DashboardUrl", new CfnOutputProps
        {
            Value = $"https://{Region}.console.aws.amazon.com/cloudwatch/home?region={Region}#dashboards:name=AWSAlliedKeyBoard",
        });
    }
}
