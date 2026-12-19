#if DEBUG
using Godot;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Servidor = Jandirus.Server.GameServer;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

public partial class MenuJogo
{
	// (2026-12-16, o pedido 417) Visita os guias sem pedir a aula nem o transporte. O reparo e interrompido na desmontagem.
	private async Tarefa FotosCapital417(GameClient cli, Func<string, Tarefa> foto)
	{
		if (Servidor.Instance is not { } srv || MenuDeInteracao.Instancia is not { } e)
			throw new InvalidOperationException("Palco da Capital incompleto");
		ulong limite = Time.GetTicksMsec() + 18_000;
		async Tarefa Pausa(double segundos = .1) => await ToSignal(GetTree().CreateTimer(segundos), SceneTreeTimer.SignalName.Timeout);
		async System.Threading.Tasks.Task<bool> Ate(Func<bool> pronto, ulong prazo = 2100)
		{
			ulong fim = Math.Min(limite, Time.GetTicksMsec() + prazo);
			while (!pronto())
			{
				if (Time.GetTicksMsec() >= fim) return false;
				await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			}
			return true;
		}
		void Tecla(Key k) => GetViewport().PushInput(new InputEventKey { PhysicalKeycode = k, Keycode = k, Pressed = true });
		bool Montada() => World.Instancia is { } w && w.LugarMontado.Zona.Equals(cli.Zone);
		var palco = srv.MontarCapital417(cli.LocalId);
		try
		{
			foreach (string guia in new[] { "baba", "kai" })
			{
				palco.Exibir(guia);
				string nome = guia == "baba" ? "Baba" : "Kai";
				string zona = guia == "baba" ? "Earth" : Alem.ZonaDoCeu;
				if (!await Ate(() => cli.Zone.Name == zona && Montada() && e.DicaNaTela.Contains(nome), 2500))
				{
					GD.PushWarning("Guia sem dica de tecla E no palco " + nome);
				}
				else
				{
					Tecla(Key.E);
					await Ate(() => e.NaTela, 450);
				}
				await foto("guia-" + guia);
				if (e.NaTela) { Tecla(Key.Escape); await Ate(() => !e.NaTela, 450); }
			}
			palco.Exibir("fora");
			if (!await Ate(() => cli.Zone.Name == "Earth" && Montada())) throw new InvalidOperationException("Exterior da Capital ausente");
			await Pausa(.28);
			await foto("capital-exterior");
			palco.Exibir("dentro");
			if (!await Ate(() => NaveGrande.EhInterior(cli.Zone, out _) && Montada())) throw new InvalidOperationException("Interior da Capital ausente");
			await Pausa(.28);
			await foto("capital-interior");
			// (2026-12-17, o pedido 420) Usar o mesmo painel de treino no conves sem assentar paredes.
			palco.Exibir("robos420");
			await Pausa(.55);
			cli.Ofertas412 = null;
			cli.SendVerbo("mundo412", "oficina");
			if (!await Ate(() => cli.Ofertas412?.Aba == "oficina")) throw new InvalidOperationException("Oficina da Capital ausente");
			var tela = cli.Ofertas412!;
			int treino = tela.Linhas.FindIndex(l => l.Botao && l.Rotulo == "Treinar com três robôs por até 5 minutos");
			if (treino < 0) throw new InvalidOperationException("Oferta da Capital ausente");
			_aberto412 = true;
			_pagina412 = treino / PorPagina412;
			_editor412 = -1;
			_assinaturas.Remove("World");
			Abrir();
			IrPara("World");
			await Pausa(.25);
			_rolagemDaPagina.ScrollVertical = 9000;
			await foto("sala420-nave-menu");
			cli.SendVerbo("mundo412", $"{tela.Nonce}|{treino}|");
			if (!await Ate(() => cli.NosRobos420 && cli.Campo420 == 500 && !Aberto))
				throw new InvalidOperationException("Treino da Capital nao iniciou a 500x");
			await Pausa(.18);
			await foto("sala420-nave");
			cli.SoltarFocado();
			cli.SendActivity(Jandirus.Net.Protocol.Activity.Parado);
			await Pausa(.3);
			_aberto412 = false;
			palco.Exibir("desligar420");
			palco.Exibir("pane");
			await Pausa(.3);
			await foto("capital-ponte");
			_aberto412 = true;
			_pagina412 = 0;
			_editor412 = -1;
			cli.Ofertas412 = null;
			_assinaturas.Remove("World");
			Abrir();
			IrPara("World");
			cli.SendVerbo("mundo412", "viagem");
			if (!await Ate(() => cli.Ofertas412?.Aba == "viagem")) throw new InvalidOperationException("Painel da Capital ausente");
			await Pausa(.2);
			var botao = _conteudo.FindChildren("*", "Button", true, false).OfType<Button>()
				.FirstOrDefault(b => b.IsVisibleInTree() && !b.IsQueuedForDeletion() && b.Text.Contains("30 s"));
			if (botao == null) throw new InvalidOperationException("Botao de reparo ausente");
			_rolagemDaPagina.EnsureControlVisible(botao);
			await foto("capital-pane");
			int? antes = cli.Ofertas412?.Nonce;
			botao.EmitSignal(BaseButton.SignalName.Pressed);
			if (!await Ate(() => cli.Ofertas412?.Nonce != antes)) throw new InvalidOperationException("Reparo sem resposta");
			await Pausa();
			_rolagemDaPagina.ScrollVertical = 10000;
			await foto("capital-reparo");
		}
		finally
		{
			if (e.NaTela) Tecla(Key.Escape);
			if (Visible) Fechar();
			_aberto412 = false;
			cli.Ofertas412 = null;
			palco.Limpar();
			await Ate(() => cli.Zone.Name == "Earth" && Montada());
			await Pausa(.2);
		}
	}
}
#endif
