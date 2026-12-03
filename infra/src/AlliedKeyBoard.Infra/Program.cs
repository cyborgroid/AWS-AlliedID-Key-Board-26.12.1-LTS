using Amazon.CDK;
using AlliedKeyBoard.Infra;

var app = new App();

// 배포 대상 계정·리전은 AWS CLI 프로필(CDK_DEFAULT_*)을 따름
var env = new Amazon.CDK.Environment
{
    Account = System.Environment.GetEnvironmentVariable("CDK_DEFAULT_ACCOUNT"),
    Region = System.Environment.GetEnvironmentVariable("CDK_DEFAULT_REGION"),
};

new AlliedKeyBoardStack(app, AlliedKeyBoardStack.DefaultStackName, new StackProps
{
    Env = env,
    Description = "AWS Allied Key Board 26.12.1 LTS - keyboard layouts (S3), test results (DynamoDB), metrics (CloudWatch)",
});

Tags.Of(app).Add("Project", "AWSAlliedKeyBoard");
Tags.Of(app).Add("Version", "26.12.1");
Tags.Of(app).Add("Channel", "LTS");

app.Synth();
