using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Autonomax.Backend.Controllers;
using Autonomax.Backend.Models;
using Autonomax.Backend.Security;
using Autonomax.Backend.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Autonomax.Backend.Tests;

public class SegurancaETenantTests
{
    [Fact]
    public void TokenService_DeveGerarJwtValidoComClaimsDoUsuario()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "Chave_Super_Secreta_De_Teste_Com_Mais_De_32_Caracteres!"
            })
            .Build();

        var usuario = new Usuario
        {
            Id = 42,
            Nome = "Allison Teste",
            Email = "allison@autonomax.com"
        };

        var token = TokenService.GerarToken(usuario, config);
        Assert.False(string.IsNullOrWhiteSpace(token));

        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(token);

        Assert.Equal("42", jwt.Claims.First(c => c.Type == "id").Value);
        Assert.Equal("42", jwt.Claims.First(c => c.Type == "nameid").Value);
        Assert.Equal("Allison Teste", jwt.Claims.First(c => c.Type == "unique_name").Value);
        Assert.Equal("allison@autonomax.com", jwt.Claims.First(c => c.Type == "email").Value);
        Assert.True(jwt.ValidTo > DateTime.UtcNow.AddHours(7));
    }

    [Fact]
    public void TokenService_DeveUsarChavePadraoQuandoConfiguracaoAusente()
    {
        var config = new ConfigurationBuilder().Build();
        var secret = TokenService.ObterChaveSecret(config);

        Assert.Equal(TokenService.ChavePadraoDesenvolvimento, secret);
    }

    [Fact]
    public async Task ValidarPosseNegocioAsync_DeveValidarEstritamenteDonoDoNegocio()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 10);
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 2, negocioId: 20);

        Assert.True(await db.ValidarPosseNegocioAsync(10, 1));
        Assert.False(await db.ValidarPosseNegocioAsync(20, 1));
        Assert.False(await db.ValidarPosseNegocioAsync(10, 2));
        Assert.False(await db.ValidarPosseNegocioAsync(0, 1));
        Assert.False(await db.ValidarPosseNegocioAsync(10, 0));
    }

    [Fact]
    public void ObterUsuarioIdAutenticado_DeveRetornarNullQuandoSemUsuarioOuClaimInvalida()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        var controllerSemAuth = TestHelpers.ConfigurarSemAutenticacao(new NegociosController(db));
        Assert.Null(controllerSemAuth.ObterUsuarioIdAutenticado());

        var controllerClaimInvalida = new NegociosController(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, "nao-eh-numero")
                    }, "TestAuth"))
                }
            }
        };
        Assert.Null(controllerClaimInvalida.ObterUsuarioIdAutenticado());
    }

    [Fact]
    public async Task IsolamentoMultiTenant_UsuarioNaoPodeAcessarDadosDeOutroNegocio()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 100);
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 2, negocioId: 200);

        var clienteUser1 = new Cliente { Nome = "Cliente Privado", NegocioId = 100 };
        var fornecedorUser1 = new Fornecedor { Nome = "Fornecedor Privado", NegocioId = 100 };
        var transacaoUser1 = new Transacao { Descricao = "Venda Privada", Valor = 500m, Tipo = "Entrada", NegocioId = 100 };
        var leadUser1 = new LeadTriagem { Nome = "Lead Privado", Cidade = "Franca", NegocioId = 100 };
        db.Clientes.Add(clienteUser1);
        db.Fornecedores.Add(fornecedorUser1);
        db.Transacoes.Add(transacaoUser1);
        db.LeadsTriagem.Add(leadUser1);
        await db.SaveChangesAsync();

        // Usuário 2 tentando acessar recursos do Negócio 100 (do Usuário 1)
        var clientesCtrl = TestHelpers.ConfigurarUsuarioAutenticado(new ClientesController(db), usuarioId: 2);
        var fornecedoresCtrl = TestHelpers.ConfigurarUsuarioAutenticado(new FornecedoresController(db), usuarioId: 2);
        var transacoesCtrl = TestHelpers.ConfigurarUsuarioAutenticado(new TransacoesController(db), usuarioId: 2);
        var dashboardCtrl = TestHelpers.ConfigurarUsuarioAutenticado(new DashboardController(db), usuarioId: 2);
        var prospeccaoCtrl = TestHelpers.ConfigurarUsuarioAutenticado(new ProspeccaoController(db), usuarioId: 2);

        var resClientes = Assert.IsType<ObjectResult>(await clientesCtrl.GetClientes(100));
        Assert.Equal(StatusCodes.Status403Forbidden, resClientes.StatusCode);

        var resClienteById = await clientesCtrl.GetById(clienteUser1.Id);
        var resClienteByIdObj = Assert.IsType<ObjectResult>(resClienteById.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, resClienteByIdObj.StatusCode);

        var resFornecedores = Assert.IsType<ObjectResult>(await fornecedoresCtrl.GetFornecedores(100));
        Assert.Equal(StatusCodes.Status403Forbidden, resFornecedores.StatusCode);

        var resTransacoes = await transacoesCtrl.GetTransacoes(100);
        var resTransacoesObj = Assert.IsType<ObjectResult>(resTransacoes.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, resTransacoesObj.StatusCode);

        var resDeleteTransacao = Assert.IsType<ObjectResult>(await transacoesCtrl.DeleteTransacao(transacaoUser1.Id));
        Assert.Equal(StatusCodes.Status403Forbidden, resDeleteTransacao.StatusCode);

        var resDashboard = Assert.IsType<ObjectResult>(await dashboardCtrl.GetDashboard(100));
        Assert.Equal(StatusCodes.Status403Forbidden, resDashboard.StatusCode);

        var resTriagem = Assert.IsType<ObjectResult>(await prospeccaoCtrl.ObterTriagem(100));
        Assert.Equal(StatusCodes.Status403Forbidden, resTriagem.StatusCode);

        var resConverter = Assert.IsType<ObjectResult>(await prospeccaoCtrl.ConverterLeadEmCliente(leadUser1.Id));
        Assert.Equal(StatusCodes.Status403Forbidden, resConverter.StatusCode);
    }

    [Fact]
    public async Task LogsSeguranca_DeveRetornarApenasLogsDoProprioUsuarioLimitadoA20MaisRecentes()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 1, negocioId: 1);
        TestHelpers.GarantirUsuarioENegocio(db, usuarioId: 2, negocioId: 2);

        var baseDate = new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
        for (int i = 1; i <= 25; i++)
        {
            db.LogsSeguranca.Add(new LogSeguranca
            {
                UsuarioId = 1,
                Evento = $"EVENTO_{i}",
                Descricao = $"Log {i}",
                Data = baseDate.AddMinutes(i)
            });
        }

        db.LogsSeguranca.Add(new LogSeguranca
        {
            UsuarioId = 2,
            Evento = "EVENTO_OUTRO_USUARIO",
            Descricao = "Não deve aparecer para usuário 1",
            Data = baseDate.AddHours(10)
        });

        await db.SaveChangesAsync();

        var controller = TestHelpers.ConfigurarUsuarioAutenticado(new LogsSegurancaController(db), usuarioId: 1);
        var result = await controller.GetLogs();
        var logs = Assert.IsAssignableFrom<IEnumerable<LogSeguranca>>(result.Value).ToList();

        Assert.Equal(20, logs.Count);
        Assert.All(logs, l => Assert.Equal(1, l.UsuarioId));
        Assert.Equal("EVENTO_25", logs.First().Evento);
        Assert.Equal("EVENTO_6", logs.Last().Evento);
    }

    [Fact]
    public async Task LogsSeguranca_DeveRetornarUnauthorizedQuandoSemAutenticacao()
    {
        var db = TestHelpers.CriarBancoEmMemoria();
        var controller = TestHelpers.ConfigurarSemAutenticacao(new LogsSegurancaController(db));

        var result = await controller.GetLogs();
        Assert.IsType<UnauthorizedResult>(result.Result);
    }
}
