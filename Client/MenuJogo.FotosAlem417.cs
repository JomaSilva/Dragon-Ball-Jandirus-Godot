#if DEBUG
using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Servidor = Jandirus.Server.GameServer;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

public partial class MenuJogo
{
	// (2026-12-16, o pedido 417) No mesmo viewport, a lista, o retorno na mesa e o painel de quem espera no Outro Mundo.
	private async Tarefa FotosAlem417(GameClient cli, Func<string, Tarefa> foto)
	{
		if (Servidor.Instance is not { } srv || MenuDeInteracao.Instancia is not { } e || TelaDaMente.Instancia is not { } lista)
			throw new InvalidOperationException("Palco do Outro Mundo incompleto");
		async Tarefa Quadros(int n)
		{
			for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		}
		async Tarefa Ate(Func<bool> pronto, string etapa)
		{
			ulong fim = Time.GetTicksMsec() + 15_000;
			while (!pronto())
			{
				if (Time.GetTicksMsec() >= fim) throw new InvalidOperationException("Foto do Outro Mundo: " + etapa);
				await Quadros(1);
			}
		}
		void Tecla(Key k) => GetViewport().PushInput(new InputEventKey { PhysicalKeycode = k, Keycode = k, Pressed = true });
		string terra = cli.Zone.Name;
		var voltar = srv.FotoDoAlem417(cli.LocalId, mente: true);
		try
		{
			await Ate(() => lista.NaTela && SaidaDaMente.NaMente, "lista da mente");
			await foto("mente-sagas");
		}
		finally { voltar(); }
		await Ate(() => !lista.NaTela && cli.Zone.Name == terra, "acordar");
		await Quadros(5);

		voltar = srv.FotoDoAlem417(cli.LocalId, mente: false);
		try
		{
			await Ate(() => cli.Sheet.Morto && Alem.EhOAlem(cli.Zone.Name) && e.DicaNaTela.Contains("Enma"), "mesa do Enma");
			Tecla(Key.E);
			await Ate(() => e.NaTela && e.BotoesDesenhados().Any(x => x.Contains("15")), "opcao de retorno");
			await foto("enma-retorno");
			Tecla(Key.Escape);
			await Ate(() => !e.NaTela, "fechamento da mesa");
			AbrirSagas417(cli);
			await Ate(() => cli.Ofertas412?.Aba == "alem", "relogio de retorno");
			await Quadros(4);
			_rolagemDaPagina.ScrollVertical = 298;
			await foto("alem-espera");
		}
		finally
		{
			if (e.NaTela) Tecla(Key.Escape);
			if (Visible) Fechar();
			_aberto412 = false;
			cli.Ofertas412 = null;
			voltar();
		}
		await Ate(() => !cli.Sheet.Morto && cli.Zone.Name == terra, "volta a Terra");
		await Quadros(5);

		// (2026-12-16, o pedido 417) Fotografa o aviso se o host ja tiver acesso a aba de administracao.
		try
		{
			Abrir();
			IrPara("Admin");
			await Quadros(8);
			var nota = _conteudo.FindChildren("*", "Label", true, false).OfType<Label>()
				.FirstOrDefault(l => l.IsVisibleInTree() && !l.IsQueuedForDeletion() && l.Text.Contains("Enma") && l.Text.Contains("15"));
			if (nota != null)
			{
				_rolagemDaPagina.EnsureControlVisible(nota);
				await Quadros(4);
				await foto("admin-enma");
			}
		}
		finally { Fechar(); }
	}
}
#endif
