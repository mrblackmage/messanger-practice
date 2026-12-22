using System.ComponentModel.DataAnnotations;

namespace Messenger.Core.Models;

public class User
{
    public Guid Id { get; set; } // Уникальный идентификатор пользователя
    public string? IdentityUserId { get; set; }
    public string Name { get; set; } = string.Empty; // Имя пользователя (отображается в интерфейсе)
    public string Email { get; set; } = string.Empty; // Email для входа (должен быть уникальным)
    public string? Provider { get; set; } // Google, GitHub, Local
    public Guid RoleId { get; set; }// Внешний ключ на роль
    public Role Role { get; set; } = null!;// Навигационное свойство: роль пользователя
    
    // Навигационное свойство: все сообщения, отправленные этим пользователем
    public ICollection<Message> SentMessages { get; set; } = new List<Message>();
    // Навигационное свойство: все сообщения, полученные этим пользователем
    public ICollection<Message> ReceivedMessages { get; set; } = new List<Message>();
}