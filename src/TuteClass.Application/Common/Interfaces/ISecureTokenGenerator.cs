namespace TuteClass.Application.Common.Interfaces;

public interface ISecureTokenGenerator
{
    string GenerateToken(int byteLength = 32);

    string GenerateNumericCode(int length = 6);
}
