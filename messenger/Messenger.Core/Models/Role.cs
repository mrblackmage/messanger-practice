namespace Messenger.Core.Models;

// Роль пользователя (Admin или User)
public class Role
{
    public Guid Id { get; set; } // Уникальный идентификатор роли
    public string Name { get; set; } = string.Empty; // Admin, User
    // Навигационное свойство: все пользователи с этой ролью
    public ICollection<User> Users { get; set; } = new List<User>();
}