using MediatR;
using Microsoft.AspNetCore.Identity;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

public sealed class CreateUserHandler : IRequestHandler<CreateUserCommand, Guid>
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher<User> _passwordHasher;

    public CreateUserHandler(IUserRepository userRepository, IPasswordHasher<User> passwordHasher)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
    }


    public async Task<Guid> Handle(CreateUserCommand request, CancellationToken cancellationToken)
    {
        var user = new User(request.Username, request.Email, request.Password, request.FirstName, request.LastName, request.PhoneNumber);
        
        var passwordHash = _passwordHasher.HashPassword(user, request.Password);
        user.SetPasswordHash(passwordHash);
        
        await _userRepository.AddAsync(user, cancellationToken);
        
        return user.Id;
    }
}
