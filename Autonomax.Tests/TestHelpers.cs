using System.Security.Claims;
using System.Text.Json;
using Autonomax.Backend.Data;
using Autonomax.Backend.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Autonomax.Backend.Tests;

public static class TestHelpers
{
    public static AppDbContext CriarBancoEmMemoria()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    public static (Usuario Usuario, Negocio Negocio) GarantirUsuarioENegocio(
        AppDbContext db,
        int usuarioId = 1,
        int negocioId = 1,
        string? nomeNegocio = null)
    {
        var usuario = db.Usuarios.FirstOrDefault(u => u.Id == usuarioId);
        if (usuario == null)
        {
            usuario = new Usuario
            {
                Id = usuarioId,
                Nome = $"Usuario Teste {usuarioId}",
                Email = $"usuario{usuarioId}@autonomax.test",
                SenhaHash = BCrypt.Net.BCrypt.HashPassword("Senha@123")
            };
            db.Usuarios.Add(usuario);
        }

        var negocio = db.Negocios.FirstOrDefault(n => n.Id == negocioId);
        if (negocio == null)
        {
            negocio = new Negocio
            {
                Id = negocioId,
                Nome = nomeNegocio ?? $"Negocio {negocioId}",
                UsuarioId = usuarioId
            };
            db.Negocios.Add(negocio);
        }

        db.SaveChanges();
        return (usuario, negocio);
    }

    public static T ConfigurarUsuarioAutenticado<T>(T controller, int usuarioId, string? email = null)
        where T : ControllerBase
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuarioId.ToString()),
            new("id", usuarioId.ToString()),
            new(ClaimTypes.Name, $"Usuario {usuarioId}")
        };

        if (!string.IsNullOrWhiteSpace(email))
        {
            claims.Add(new Claim(ClaimTypes.Email, email));
        }

        var identity = new ClaimsIdentity(claims, "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal }
        };

        return controller;
    }

    public static T ConfigurarSemAutenticacao<T>(T controller)
        where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        return controller;
    }

    public static JsonDocument SerializarParaJson(object? valor)
    {
        var json = JsonSerializer.Serialize(valor);
        return JsonDocument.Parse(json);
    }
}
