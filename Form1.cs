/*
==================================================================================================================================
TEMETRIA 2026 - ZEBU FODA

Desenvolvido por: @cassio_fermiano_
==================================================================================================================================  
 */

using GMap.NET;
using GMap.NET.MapProviders;
using GMap.NET.WindowsForms;
using GMap.NET.WindowsForms.Markers;
using GMap.NET.WindowsForms.ToolTips;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using static System.Windows.Forms.LinkLabel;
using System.Media;

namespace TELEMETRIA_NAC
{
    public partial class ZEBU : Form
    {
        delegate void funcaoRecepcao();

        // Variáveis para o som
        private SoundPlayer playerAlertaTemp;
        private SoundPlayer playerAlertaCombustivel;
        private SoundPlayer playerAlertaBateria;
        private bool percursoIniciado = false;

        // Variáveis para a animação fluida dos painéis
        private int alvoLarguraRPM = 0;
        private int alvoAlturaVelocidade = 0;
        private Timer timerAnimacaoPaineis;

        // Variáveis de suavização do GPS e controle de configuração
        private double alvoLat = 0;
        private double alvoLon = 0;
        private double atualLat = 0;
        private double atualLon = 0;
        private bool mapasConfigurados = false; // Evita reconfigurar o mapa a cada 200ms


        // Flags de controlo para não "spammar" o som
        private bool alertaTempTocado = false;
        private bool alertaCombTocado = false;
        private bool alertaVoltPrincTocado = false;
        private bool alertaVoltAuxTocado = false;
        // ------------------------------------------------------------------------------------------------------
        // CONTROLE DE VOLTAS
        // ------------------------------------------------------------------------------------------------------

        private int contadorVoltas = 0;
        private double latLargada = 0;
        private double lonLargada = 0;
        private bool pontoLargadaDefinido = false;
        private bool carroAfastouDaLargada = false;

        // Variáveis para os ícones personalizados do carro nos mapas
        private GMap.NET.WindowsForms.GMapOverlay camadaMarcadoresPainel;
        private GMap.NET.WindowsForms.GMapMarker iconeCarroPainel;

        private GMap.NET.WindowsForms.GMapOverlay camadaMarcadoresPercurso;
        private GMap.NET.WindowsForms.GMapMarker iconeCarroPercurso;

        // ------------------------------------------------------------------------------------------------------
        string caminhoArquivo = "dados_telemetria.csv";  // Este continua sendo o manipulado para os relatórios
        string caminhoArquivoBruto = "dados_brutos.csv"; // Arquivo que vai guardar exatamente como chegou
        object travaArquivo = new object();
        // ------------------------------------------------------------------------------------------------------

        // Variáveis para desenhar o percurso no mapa
        private GMapOverlay overlayPercurso;
        private GMapRoute rotaPercurso;
        private List<PointLatLng> pontosPercurso;

        public ZEBU()
        {
            InitializeComponent();

            // Passo 2: Criação da thread de recepção
            serialPort1.DataReceived += new SerialDataReceivedEventHandler(SerialPort1_DataReceived);

            // Inicializa os players de som apontando para a pasta Sons
            string pastaSons = System.IO.Path.Combine(Application.StartupPath, "Sons");

            // Certifique-se de que os nomes dos arquivos batem com os que você tem
            playerAlertaTemp        = new SoundPlayer(System.IO.Path.Combine(pastaSons, "alerta_temp.wav"));
            playerAlertaCombustivel = new SoundPlayer(System.IO.Path.Combine(pastaSons, "alerta_combustivel.wav"));
            playerAlertaBateria     = new SoundPlayer(System.IO.Path.Combine(pastaSons, "alerta_bateria.wav"));

            // Configura o timer de animação a ~60 FPS (16 milissegundos)
            timerAnimacaoPaineis = new Timer();
            timerAnimacaoPaineis.Interval = 16;
            timerAnimacaoPaineis.Tick += TimerAnimacaoPaineis_Tick;
            timerAnimacaoPaineis.Start();
        }

        GMapOverlay markersOverlay = new GMapOverlay();

        // Passo 3: Delegando a thread na função criada
        private void SerialPort1_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            funcaoRecepcao recepcaodelegate = new funcaoRecepcao(RecepcaoSerial);
            Invoke(recepcaodelegate);
        }


        string chtxt = null;
        string chtxt1 = null;
        List<string> bufferLinhas = new List<string>();
        long tempX = 0;


        // Passo 1: Criando a função de recepção de dados pela porta serial
        public void RecepcaoSerial()
        {
            try
            {
                // 1. Recebe o dado bruto
                string linha = serialPort1.ReadLine();

                if (string.IsNullOrWhiteSpace(linha))
                    return;

                // 2. Salva nos arquivos CSV
                SalvarArquivosCSV(linha);

                // 3. Atualiza o buffer de log na tela
                AtualizarBufferRecepcao(linha);

                // 4. Extrai e valida os dados (Fatiamento)
                string raw = (linha ?? string.Empty).Trim();

                // Se o separador agora for VÍRGULA, mude o '*' para ',' na linha abaixo:
                if (!string.IsNullOrEmpty(raw) && char.IsDigit(raw[0])) // Removi a verificação do asterisco no final para ser mais flexível
                {
                    // Faz o split usando o separador correto (coloque ',' se for separado por vírgula)
                    string[] leitura = raw.Split(new char[] { '*' }, StringSplitOptions.RemoveEmptyEntries)
                                          .Select(s => s.Trim()).ToArray();

                    // Verifica se chegaram os 7 itens do novo protocolo (índices 0 a 6)
                    // Mudou de 8 para 7!
                    if (leitura != null && leitura.Length >= 7)
                    {
                        // 5. Atualiza os componentes visuais
                        this.Invoke(new MethodInvoker(delegate
                        {
                            // 1. Atualiza os textos da tela com a nova ordem
                            AtualizarLabels(leitura);

                            // 2. Lat e Lon agora são índices 5 e 6
                            AtualizarMapas(leitura[5], leitura[6]);
                            AtualizarContadorVoltas(leitura[5], leitura[6]);

                            // Substitua "lblHoras" e "lblMinutos" pelo nome real que você deu a elas no Design
                            lblHoras.Text = leitura[2];
                            lblMinutos.Text = leitura[3];

                            // 3. Gráficos (Atenção: A função AtualizarGraficos também tem que usar [0] e [1])
                            AtualizarGraficos(leitura);

                            // 4. Painéis de Cores (Apenas os que sobraram no protocolo)
                            AtualizarPainelVelocidade(leitura[0]);
                            AtualizarPainelTemperatura(leitura[1]);
                            AtualizarPainelBateriaPrincipal(leitura[4]); // Voltímetro é o 4
                            AtualizarPainelRPM(leitura[0]);

                        }));
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Erro na recepção serial: " + ex.Message);
            }
        }

        #region ARQUIVO CSV
        private void SalvarArquivosCSV(string linha)
        {
            if (string.IsNullOrWhiteSpace(linha)) return;

            try
            {
                string dadoBruto = linha.Replace("\r", "").Replace("\n", "");
                string linhaParaSalvarBruta = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss},{dadoBruto}\n";

                // Limpa a string (substitui asterisco por vírgula caso o arduino ainda mande asterisco)
                string dadoLimpo = linha.Replace("\r", "").Replace("\n", "").Replace("*", ",").TrimEnd(',');
                string linhaParaSalvarManipulada = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss},{dadoLimpo}\n";

                lock (travaArquivo)
                {
                    if (!System.IO.File.Exists(caminhoArquivoBruto))
                        System.IO.File.WriteAllText(caminhoArquivoBruto, "Data_Hora,Dados_Brutos\n");

                    if (!System.IO.File.Exists(caminhoArquivo))
                    {
                        // =================================================================================
                        // CABEÇALHO NOVO PROTOCOLO: 
                        // Data, Velocidade, Temperatura, Horas, Minutos, Voltímetro, Latitude, Longitude
                        // =================================================================================
                        System.IO.File.WriteAllText(caminhoArquivo, "Data_Hora,Velocidade,Temperatura,Horas,Minutos,Voltimetro,Latitude,Longitude\n");
                    }

                    System.IO.File.AppendAllText(caminhoArquivoBruto, linhaParaSalvarBruta);
                    System.IO.File.AppendAllText(caminhoArquivo, linhaParaSalvarManipulada);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Erro ao salvar no arquivo: " + ex.Message);
            }
        }

        #endregion

        #region ATUALIZAR A RECEPÇÃO SERIAL
        private void AtualizarBufferRecepcao(string linha)
        {
            this.Invoke(new MethodInvoker(delegate
            {
                bufferLinhas.Add(linha);
                if (bufferLinhas.Count > 9)
                    bufferLinhas.RemoveAt(0);

                txtRecepcao.Text = string.Join(Environment.NewLine, bufferLinhas);
                txtRecepcao_Linha.Text = linha;
            }));
        }


        private string[] ExtrairDados(string raw)
        {
            raw = raw.Trim();
            if (!string.IsNullOrEmpty(raw) && char.IsDigit(raw[0]))
            {
                // Se o seu Arduino envia por vírgulas, cortamos por vírgula. Se for asterisco, troque para '*'.
                return raw.Split(new char[] { ',', '*' }, StringSplitOptions.RemoveEmptyEntries)
                          .Select(s => s.Trim())
                          .ToArray();
            }
            return null;
        }

        #endregion

        #region ATUALIZAR LABELS
        private void AtualizarLabels(string[] leitura)
        {
            // NOVO PROTOCOLO: 
            // [0] Velocidade | [1] Temperatura | [2] Horas | [3] Minutos | [4] Voltímetro | [5] Lat | [6] Lon

            lblPainel_Velocidade.Text = leitura[0];
            lblVelocidade.Text = leitura[0];

            lblPainel_Temperatura.Text = leitura[1];
            lblTemperatura.Text = leitura[1];

            // Quando criar as labels de tempo, descomente as linhas abaixo e coloque o nome delas:
            // lblHoras.Text = leitura[2];
            // lblMinutos.Text = leitura[3];

            lblPainel_Volt_Princ.Text = leitura[4];
            lblVoltimetro_Principal.Text = leitura[4];

            lblLatitude.Text = leitura[5];
            lblLongitude.Text = leitura[6];



            //lblTemperatura.Text = leitura[1];
            //lblVelocidade.Text = leitura[0];
            //lblVoltimetro_Auxiliar.Text = leitura[4];
            //lblVoltimetro_Principal.Text = leitura[4];
            //lblCombustivel.Text = leitura[4];
            lblRPM.Text = leitura[0];
            //lblLatitude.Text = leitura[5];
            //lblLongitude.Text = leitura[6];

            lblPainel_RPM.Text = leitura[0];
            //lblPainel_Temperatura.Text = leitura[0];
            //lblPainel_Velocidade.Text = leitura[1];
            //lblPainel_Volt_Aux.Text = leitura[4];
            //lblPainel_Volt_Princ.Text = leitura[4];
        }
        #endregion

        #region MAPAS:
        private void AtualizarMapas(string latitudeString, string longitudeString)
        {
            if (double.TryParse(latitudeString, NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
                double.TryParse(longitudeString, NumberStyles.Float, CultureInfo.InvariantCulture, out double lon))
            {
                // 1. CONFIGURAÇÃO INICIAL (Roda apenas na primeira vez que recebe sinal)
                if (mapasConfigurados == false)
                {
                    GMap.NET.GMaps.Instance.Mode = GMap.NET.AccessMode.ServerAndCache;

                    // --- Configura mapa 1 (Painel) ---
                    mapa_painel.MapProvider = GMap.NET.MapProviders.GoogleMapProvider.Instance;
                    mapa_painel.MinZoom = 2;
                    mapa_painel.MaxZoom = 22;
                    mapa_painel.Zoom = 16;
                    mapa_painel.DragButton = MouseButtons.Left;
                    mapa_painel.ShowCenter = false; // MÁGICA 1: ESCONDE A CRUZ VERMELHA!

                    // --- Configura mapa 2 (Percurso) ---
                    mapa_percurso.MapProvider = GMap.NET.MapProviders.GoogleMapProvider.Instance;
                    mapa_percurso.MinZoom = 2;
                    mapa_percurso.MaxZoom = 22;
                    mapa_percurso.Zoom = 18;
                    mapa_percurso.DragButton = MouseButtons.Left;
                    mapa_percurso.ShowCenter = false; // MÁGICA 1: ESCONDE A CRUZ VERMELHA!

                    // Define a posição inicial instantânea
                    atualLat = lat;
                    atualLon = lon;
                    GMap.NET.PointLatLng posicaoInicial = new GMap.NET.PointLatLng(atualLat, atualLon);
                    mapa_painel.Position = posicaoInicial;
                    mapa_percurso.Position = posicaoInicial;

                    // Pega o caminho de onde o programa está rodando (que é a sua pasta bin\Debug) e junta com a pasta Imagens
                    string caminhoImagem = System.IO.Path.Combine(Application.StartupPath, "Imagens", "Baja.png");

                    // Carrega a imagem com segurança
                    Bitmap imagemDoCarro = new Bitmap(caminhoImagem);

                    // Prepara o marcador do Painel
                    camadaMarcadoresPainel = new GMap.NET.WindowsForms.GMapOverlay("marcadoresPainel");
                    iconeCarroPainel = new GMap.NET.WindowsForms.Markers.GMarkerGoogle(posicaoInicial, imagemDoCarro);

                    // ---> OFFSET DO PAINEL ADICIONADO AQUI <---
                    iconeCarroPainel.Offset = new Point(-imagemDoCarro.Width / 2, -imagemDoCarro.Height / 2);

                    camadaMarcadoresPainel.Markers.Add(iconeCarroPainel);
                    mapa_painel.Overlays.Add(camadaMarcadoresPainel);

                    // Prepara o marcador do Percurso
                    camadaMarcadoresPercurso = new GMap.NET.WindowsForms.GMapOverlay("marcadoresPercurso");
                    iconeCarroPercurso = new GMap.NET.WindowsForms.Markers.GMarkerGoogle(posicaoInicial, imagemDoCarro);

                    // ---> OFFSET DO PERCURSO ADICIONADO AQUI <---
                    iconeCarroPercurso.Offset = new Point(-imagemDoCarro.Width / 2, -imagemDoCarro.Height / 2);

                    camadaMarcadoresPercurso.Markers.Add(iconeCarroPercurso);
                    mapa_percurso.Overlays.Add(camadaMarcadoresPercurso);

                    mapasConfigurados = true; // Trava de segurança ativada!
                }

                // 2. ATUALIZA O ALVO DA ANIMAÇÃO (Para o Timer fazer o trabalho suave)
                alvoLat = lat;
                alvoLon = lon;

                // 3. DESENHA A LINHA DA PISTA (Rastro)
                // Usamos o 'lat' e 'lon' REAIS do Arduino para a linha não ficar borrada
                AtualizarCaminhoPercurso(lat, lon);
            }
        }

        private void AtualizarContadorVoltas(string latitudeString, string longitudeString)
        {
            if (percursoIniciado == false) return;

            // Tenta converter os textos recebidos da Serial em números com casas decimais
            if (double.TryParse(latitudeString, NumberStyles.Any, CultureInfo.InvariantCulture, out double lat) &&
                double.TryParse(longitudeString, NumberStyles.Any, CultureInfo.InvariantCulture, out double lon))
            {
                // 1. Define o ponto de largada assim que receber a primeira coordenada válida
                if (pontoLargadaDefinido == false && lat != 0 && lon != 0)
                {
                    latLargada = lat;
                    lonLargada = lon;
                    pontoLargadaDefinido = true;

                    // Garante que o contador começa no zero no painel
                    this.Invoke(new MethodInvoker(delegate { lblVoltas.Text = "0"; }));
                }
                else if (pontoLargadaDefinido == true)
                {
                    // 2. Calcula a que distância o carro está da linha de largada
                    double distanciaDaLargada = CalcularDistanciaMetros(latLargada, lonLargada, lat, lon);

                    // 3. Verifica se o carro já se afastou (mais de 50 metros)
                    if (distanciaDaLargada > 50.0 && carroAfastouDaLargada == false)
                    {
                        carroAfastouDaLargada = true; // O carro está no meio da pista!
                    }

                    // 4. Se ele já estava no percurso e agora voltou para perto da largada (ex: raio de 15 metros)
                    if (carroAfastouDaLargada == true && distanciaDaLargada <= 15.0)
                    {
                        // COMPLETOU A VOLTA!
                        contadorVoltas++;

                        // Atualiza a Label na tela
                        this.Invoke(new MethodInvoker(delegate { lblVoltas.Text = contadorVoltas.ToString(); }));

                        // Reseta a flag para esperar a próxima volta
                        carroAfastouDaLargada = false;
                    }
                }
            }
        }


        #endregion

        #region GRÁFICOS:
        private void AtualizarGraficos(string[] leitura)
        {
            // NOVO PROTOCOLO: [0] Velocidade | [1] Temperatura | [4] Voltímetro

            // Atualiza os outros gráficos que já funcionavam
            chart_veloc_temp.Series[0].Points.AddXY(tempX, leitura[0]);
            chart_veloc_temp.Series[1].Points.AddXY(tempX, leitura[1]);
            chartvisor.Series[0].Points.AddXY(tempX, leitura[0]);
            chart_temp_est.Series[0].Points.AddXY(tempX, leitura[1]);

            // =========================================================
            // GRÁFICO VELOCIDADE VS "COMBUSTÍVEL" (AGORA É BATERIA)
            // =========================================================
            chart_velo_comb.Series[0].Points.AddXY(tempX, leitura[0]); // Linha 1: Velocidade
            chart_velo_comb.Series[1].Points.AddXY(tempX, leitura[4]); // Linha 2: Voltímetro (Bateria)

            int limitePontos = 30;
            if (tempX > limitePontos)
            {
                chart_veloc_temp.Series[0].Points.RemoveAt(0);
                chart_veloc_temp.Series[1].Points.RemoveAt(0);
                chartvisor.Series[0].Points.RemoveAt(0);
                chart_temp_est.Series[0].Points.RemoveAt(0);

                // Remove os pontos antigos deste gráfico também para ele andar para o lado
                chart_velo_comb.Series[0].Points.RemoveAt(0);
                chart_velo_comb.Series[1].Points.RemoveAt(0);

                // Atualiza a escala X deste gráfico
                chart_velo_comb.ChartAreas[0].AxisX.Minimum = tempX - limitePontos;
                chart_velo_comb.ChartAreas[0].AxisX.Maximum = tempX;

                // Escalas dos outros gráficos
                chart_veloc_temp.ChartAreas[0].AxisX.Minimum = tempX - limitePontos;
                chart_veloc_temp.ChartAreas[0].AxisX.Maximum = tempX;
                chartvisor.ChartAreas[0].AxisX.Minimum = tempX - limitePontos;
                chartvisor.ChartAreas[0].AxisX.Maximum = tempX;
                chart_temp_est.ChartAreas[0].AxisX.Minimum = tempX - limitePontos;
                chart_temp_est.ChartAreas[0].AxisX.Maximum = tempX;
            }
            tempX++;
        }
        #endregion

        private void AtualizarPainelCombustivel(string leituraCombustivel)
        {
            // Usa apenas UM TryParse para garantir a conversão e cria a variável 'comb' uma única vez
            if (Double.TryParse(leituraCombustivel, NumberStyles.Any, CultureInfo.InvariantCulture, out double comb))
            {
                // -----------------------------------------------------------------
                // 1. LÓGICA VISUAL (Cores dos Painéis)
                // -----------------------------------------------------------------

                // Combustível zerado (Todos os painéis apagados/prata)
                if (comb <= 0)
                {
                    pnlMax_Comb.BackColor = Color.Silver;
                    pnlMed_Comb.BackColor = Color.Silver;
                    pnlMed_Baixo_Comb.BackColor = Color.Silver;
                    pnlBaixo_Comb.BackColor = Color.Silver;
                }
                // Combustível na reserva (Até 25%)
                else if (comb > 0 && comb <= 25)
                {
                    pnlMax_Comb.BackColor = Color.Silver;
                    pnlMed_Comb.BackColor = Color.Silver;
                    pnlMed_Baixo_Comb.BackColor = Color.Silver;
                    pnlBaixo_Comb.BackColor = Color.Red;
                }
                // Combustível entre 26% e 50%
                else if (comb > 25 && comb <= 50)
                {
                    pnlMax_Comb.BackColor = Color.Silver;
                    pnlMed_Comb.BackColor = Color.Silver;
                    pnlMed_Baixo_Comb.BackColor = Color.Yellow;
                    pnlBaixo_Comb.BackColor = Color.Red;
                }
                // Combustível entre 51% e 75%
                else if (comb > 50 && comb <= 75)
                {
                    pnlMax_Comb.BackColor = Color.Silver;
                    pnlMed_Comb.BackColor = Color.Lime;
                    pnlMed_Baixo_Comb.BackColor = Color.Yellow;
                    pnlBaixo_Comb.BackColor = Color.Red;
                }
                // Combustível Cheio (Acima de 75%)
                else if (comb > 75)
                {
                    pnlMax_Comb.BackColor = Color.Blue;
                    pnlMed_Comb.BackColor = Color.Lime;
                    pnlMed_Baixo_Comb.BackColor = Color.Yellow;
                    pnlBaixo_Comb.BackColor = Color.Red;
                }

                // -----------------------------------------------------------------
                // 2. LÓGICA DO ALERTA SONORO
                // -----------------------------------------------------------------

                // NÍVEL SEGURO (Acima de 25%)
                if (comb > 25)
                {
                    // RESET DA FLAG: Se o piloto reabastecer e o nível passar de 25%, 
                    // a flag é resetada para que o alerta possa tocar de novo no futuro.
                    alertaCombTocado = false;

                    pnlCombustivel.BackColor = Color.Black;
                }
                // NÍVEL CRÍTICO / RESERVA (Abaixo ou igual a 25%)
                else if (comb <= 25)
                {
                    // Verifica se o som JÁ FOI tocado para esta ocorrência
                    if (alertaCombTocado == false)
                    {
                        try
                        {
                            // Toca o som de alerta configurado
                            playerAlertaCombustivel.Play();

                            // Marca que já tocou, assim nos próximos 200ms ele não toca de novo
                            alertaCombTocado = true;
                            // MessageBox.Show("COMBUSTÍVEL BAIXO!");


                            pnlCombustivel.BackColor = Color.Maroon;
                        }
                        catch (Exception ex)
                        {
                            // Se der erro, avisa na ecrã
                            MessageBox.Show("Erro ao tocar som de combustível: " + ex.Message, "Aviso de Áudio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            alertaCombTocado = true;
                        }
                    }
                }
            }
        }

        private void AtualizarPainelBateriaPrincipal(string leituraBateria)
        {
            // Usa a conversão segura para evitar erros com ponto e vírgula
            if (Double.TryParse(leituraBateria, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double battery_1))
            {
                // LÓGICA DE CORES DOS PAINÉIS
                if (battery_1 > 11)
                {
                    pnlMax_Volt_Princ.BackColor = Color.Blue;
                    pnlAlto_Volt_Princ.BackColor = Color.Lime;
                    pnlMed_Volt_Princ.BackColor = Color.Yellow;
                    pnlBaixo_Volt_Princ.BackColor = Color.Red;
                }
                else if (battery_1 >= 10 && battery_1 <= 11)
                {
                    pnlMax_Volt_Princ.BackColor = Color.Silver;
                    pnlAlto_Volt_Princ.BackColor = Color.Lime;
                    pnlMed_Volt_Princ.BackColor = Color.Yellow;
                    pnlBaixo_Volt_Princ.BackColor = Color.Red;
                }
                else if (battery_1 >= 8 && battery_1 < 10)
                {
                    pnlMax_Volt_Princ.BackColor = Color.Silver;
                    pnlAlto_Volt_Princ.BackColor = Color.Silver;
                    pnlMed_Volt_Princ.BackColor = Color.Yellow;
                    pnlBaixo_Volt_Princ.BackColor = Color.Red;
                }
                else if (battery_1 >= 7 && battery_1 < 8)
                {
                    pnlMax_Volt_Princ.BackColor = Color.Silver;
                    pnlAlto_Volt_Princ.BackColor = Color.Silver;
                    pnlMed_Volt_Princ.BackColor = Color.Silver;
                    pnlBaixo_Volt_Princ.BackColor = Color.Red;
                }

                else if (battery_1 < 7)
                {
                    pnlMax_Volt_Princ.BackColor = Color.Silver;
                    pnlAlto_Volt_Princ.BackColor = Color.Silver;
                    pnlMed_Volt_Princ.BackColor = Color.Silver;
                    pnlBaixo_Volt_Princ.BackColor = Color.Silver;
                }

                // LÓGICA DO ALERTA (Usando a flag da bateria PRINCIPAL)
                if (battery_1 >= 7)
                {
                    alertaVoltPrincTocado = false;
                    pnlBateria.BackColor = Color.Black;
                }
                else if (battery_1 < 7)
                {
                    if (alertaVoltPrincTocado == false)
                    {
                        try
                        {
                            playerAlertaBateria.Play();
                            alertaVoltPrincTocado = true;
                            pnlBateria.BackColor = Color.Maroon;
                        }
                        catch (Exception ex)
                        {
                            alertaVoltPrincTocado = true; // Corrigido: Estava alertaCombTocado!
                            Task.Run(() =>
                            {
                                MessageBox.Show("Erro ao tocar som da bateria principal: " + ex.Message, "Aviso de Áudio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            });
                        }
                    }
                }
            }
        }

        private void AtualizarPainelBateriaAuxiliar(string leituraBateria)
        {
            // Usa a conversão segura
            if (Double.TryParse(leituraBateria, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double battery_2))
            {
                // LÓGICA DE CORES DOS PAINÉIS
                if (battery_2 > 11)
                {
                    pnlMax_Volt_Aux.BackColor = Color.Blue;
                    pnlAlto_Volt_Aux.BackColor = Color.Lime;
                    pnlMed_Volt_Aux.BackColor = Color.Yellow;
                    pnlBaixo_Volt_Aux.BackColor = Color.Red;
                }
                else if (battery_2 >= 10 && battery_2 <= 11)
                {
                    pnlMax_Volt_Aux.BackColor = Color.Silver;
                    pnlAlto_Volt_Aux.BackColor = Color.Lime;
                    pnlMed_Volt_Aux.BackColor = Color.Yellow;
                    pnlBaixo_Volt_Aux.BackColor = Color.Red;
                }
                else if (battery_2 >= 8 && battery_2 < 10)
                {
                    pnlMax_Volt_Aux.BackColor = Color.Silver;
                    pnlAlto_Volt_Aux.BackColor = Color.Silver;
                    pnlMed_Volt_Aux.BackColor = Color.Yellow;
                    pnlBaixo_Volt_Aux.BackColor = Color.Red;
                }
                else if (battery_2 >= 7 && battery_2 < 8)
                {
                    pnlMax_Volt_Aux.BackColor = Color.Silver;
                    pnlAlto_Volt_Aux.BackColor = Color.Silver;
                    pnlMed_Volt_Aux.BackColor = Color.Silver;
                    pnlBaixo_Volt_Aux.BackColor = Color.Red;
                }
                else if (battery_2 < 7)
                {
                    pnlMax_Volt_Aux.BackColor = Color.Silver;
                    pnlAlto_Volt_Aux.BackColor = Color.Silver;
                    pnlMed_Volt_Aux.BackColor = Color.Silver;
                    pnlBaixo_Volt_Aux.BackColor = Color.Silver;
                }

                // LÓGICA DO ALERTA (Usando a flag da bateria AUXILIAR)
                if (battery_2 >= 7)
                {
                    alertaVoltAuxTocado = false;
                    pnlBateria.BackColor = Color.Black;
                }
                else if (battery_2 < 7)
                {
                    if (alertaVoltAuxTocado == false)
                    {
                        try
                        {
                            playerAlertaBateria.Play();
                            alertaVoltAuxTocado = true;
                            pnlBateria.BackColor = Color.Maroon;
                        }
                        catch (Exception ex)
                        {
                            alertaVoltAuxTocado = true; // Corrigido: Estava alertaCombTocado!
                            Task.Run(() =>
                            {
                                MessageBox.Show("Erro ao tocar som da bateria auxiliar: " + ex.Message, "Aviso de Áudio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            });
                        }
                    }
                }
            }
        }

        private void AtualizarPainelTemperatura(string leituraTemp)
        {
            // 1. Limpa os espaços invisíveis e garante que, se vier vírgula, vira ponto
            string tempLimpa = leituraTemp.Replace(",", ".").Trim();

            // 2. O SEGREDO: InvariantCulture força o C# a entender o PONTO como decimal (ex: 27.5)
            if (Double.TryParse(tempLimpa, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double temp))
            {
                // -----------------------------------------------------------------
                // 1. LÓGICA DOS PAINÉIS DE NÍVEL (BARRAS)
                // -----------------------------------------------------------------
                if (temp <= 90)
                {
                    pnlBaixo_Temp.BackColor = Color.Lime;
                    pnlMed_Temp.BackColor = Color.Silver;
                    pnlAlta_temp.BackColor = Color.Silver;
                }
                else if (temp > 90 && temp <= 150)
                {
                    pnlBaixo_Temp.BackColor = Color.Lime;
                    pnlMed_Temp.BackColor = Color.Yellow;
                    pnlAlta_temp.BackColor = Color.Silver;
                }
                else if (temp > 150)
                {
                    pnlBaixo_Temp.BackColor = Color.Lime;
                    pnlMed_Temp.BackColor = Color.Yellow;
                    pnlAlta_temp.BackColor = Color.Red;
                }

                if (temp < 150)
                {
                    // RESET DA FLAG: Temperatura normalizou
                    alertaTempTocado = false;
                    pnlTemperatura.BackColor = Color.Black;
                }
                else if (temp >= 150)
                {
                    // Verifica se o som JÁ FOI tocado
                    if (alertaTempTocado == false)
                    {
                        try
                        {
                            // Toca o som de alerta configurado
                            playerAlertaTemp.Play();

                            alertaTempTocado = true;
                            // MessageBox.Show("TEMPERATURA ALTA!");

                            pnlTemperatura.BackColor = Color.Maroon;
                        }
                        catch (Exception ex)
                        {
                            // MUDAMOS PARA MESSAGEBOX: Se der erro, uma janela vai saltar na tela!
                            // Isso também previne que a flag seja ativada sem o som tocar.
                            MessageBox.Show("Erro ao tocar som: " + ex.Message, "Aviso de Áudio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            alertaTempTocado = true; // Marca como true para não spammar o erro
                        }
                    }
                }
            }
        }

        private void AtualizarPainelVelocidade(string leituraVelocidade)
        {
            // Converte o texto recebido para número decimal
            if (Double.TryParse(leituraVelocidade, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double velocidade))
            {
                // 1. Defina a velocidade máxima do painel (Ajuste conforme o seu carro)
                double velocidadeMaxima = 80.0;

                // 2. Pega a altura total disponível na moldura
                int alturaTotalPixels = pnlFundoVelocidade.Height;

                // 3. Regra de três para calcular os pixels
                int novaAltura = (int)((velocidade / velocidadeMaxima) * alturaTotalPixels);

                // 4. Travas de segurança para a barra não vazar da tela
                if (novaAltura > alturaTotalPixels) novaAltura = alturaTotalPixels;
                if (novaAltura < 0) novaAltura = 0;

                // 5. Aplica a altura
                alvoAlturaVelocidade = novaAltura; // Em vez de mexer na tela, apenas define o novo alvo!

                // 6. Lógica visual (Opcional) - Muda de cor se estiver perto da velocidade máxima
                if (velocidade >= (velocidadeMaxima * 0.9)) // Acima de 90% da velocidade máxima
                {
                    pnlNivelVelocidade.BackColor = Color.Red;
                }
                else
                {
                    pnlNivelVelocidade.BackColor = Color.White; // Azul clássico e limpo para velocidade
                }
            }
        }

        private void AtualizarPainelRPM(string leituraVelocidade)
        {
            // Lê a velocidade que agora alimenta o painel
            if (double.TryParse(leituraVelocidade, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double velocidadeAtual))
            {
                // 1. Limite máximo (80 km/h enche a barra toda)
                double velocidadeMaxima = 80.0;

                // 2. Pega a largura total do fundo escuro
                int larguraTotalPixels = pnlFundoRPM.Width;

                // 3. Regra de três para saber quantos pixels a barra deve ter
                int novaLargura = (int)((velocidadeAtual / velocidadeMaxima) * larguraTotalPixels);

                // 4. Travas de segurança
                if (novaLargura > larguraTotalPixels) novaLargura = larguraTotalPixels;
                if (novaLargura < 0) novaLargura = 0;

                // =================================================================
                // 5. O SEGREDO DO EFEITO: Voltar a usar a variável do seu Timer!
                // Em vez de mudar a largura na hora, mandamos o alvo para o Timer.
                // =================================================================
                alvoLarguraRPM = novaLargura;

                // 6. Lógica de Cores (Fica vermelho se passar de 65 km/h)
                if (velocidadeAtual >= 65)
                {
                    pnlNivelRPM.BackColor = Color.Red;
                }
                else
                {
                    pnlNivelRPM.BackColor = Color.Lime; // Pode trocar pela cor que usava
                }
            }
        }

        private void AtualizarEstimativasCombustivel(string leituraVelocidade, string leituraRPM, string leituraCombustivel)
        {
            // Tenta converter os dados recebidos da porta serial
            if (double.TryParse(leituraVelocidade, NumberStyles.Any, CultureInfo.InvariantCulture, out double velocidade) &&
                double.TryParse(leituraRPM, NumberStyles.Any, CultureInfo.InvariantCulture, out double rpm) &&
                double.TryParse(leituraCombustivel, NumberStyles.Any, CultureInfo.InvariantCulture, out double nivelCombustivel))
            {
                // 1. Calcular Litros no Tanque (Considerando tanque de 6.1L do GX390 e leitura em %)
                // Se a telemetria envia já em litros, mude para: double litrosNoTanque = nivelCombustivel;
                double litrosNoTanque = (nivelCombustivel / 100.0) * 6.1;

                // 2. Estimar o Consumo por Hora (L/h) com base no RPM
                // O Honda GX390 consome aprox. 3.5 L/h a 3600 RPM
                double consumoHora = 3.5 * (rpm / 3600.0);

                // Define um consumo mínimo para evitar divisões por zero e simular a marcha lenta
                if (consumoHora < 0.2) consumoHora = 0.2;

                // ----------------------------------------------------------------------
                // NOVO: 3. Cálculo do Tempo de Operação
                // ----------------------------------------------------------------------
                double tempoOperacaoHoras = litrosNoTanque / consumoHora;

                // Converte as horas decimais para um formato legível de Horas e Minutos
                TimeSpan tempoRestante = TimeSpan.FromHours(tempoOperacaoHoras);
                string tempoFormatado = $"{(int)tempoRestante.TotalHours}h {tempoRestante.Minutes}m";

                // 4. Estimar o Consumo em km/l e Autonomia em km
                double consumoKmL = 0;
                double autonomiaKm = 0;

                if (velocidade > 0)
                {
                    consumoKmL = velocidade / consumoHora;
                    autonomiaKm = litrosNoTanque * consumoKmL;
                }

                // 5. Atualizar as Labels na tela (Garante que roda na thread gráfica)
                this.Invoke(new MethodInvoker(delegate
                {
                    // Atualiza a nova label de tempo de operação
                    lblTempo_de_operacao.Text = tempoFormatado;

                    if (velocidade > 0)
                    {
                        // Veículo em movimento
                        lblConsumo.Text = $"{consumoKmL:F2} km/l";
                        lblAutonomia.Text = $"{autonomiaKm:F1} km";
                    }
                    else
                    {
                        // Veículo parado
                        lblConsumo.Text = $"{consumoHora:F2} L/h";
                        lblAutonomia.Text = "0 km"; // Parado não tem autonomia de distância
                    }
                }));
            }
        }

        private void InicializarMapaPercurso()
        {
            // 1. Inicializa a lista vazia que vai guardar as coordenadas
            pontosPercurso = new List<PointLatLng>();

            // 2. Cria uma "camada transparente" onde a linha será desenhada
            overlayPercurso = new GMapOverlay("camada_rota");

            // 3. Cria a rota e define a cor e espessura da linha (ex: Vermelho, espessura 4)
            rotaPercurso = new GMapRoute(pontosPercurso, "Caminho do Veículo");
            rotaPercurso.Stroke = new Pen(Color.Red, 4);

            // 4. Adiciona a rota na camada, e a camada no mapa_percurso
            overlayPercurso.Routes.Add(rotaPercurso);
            mapa_percurso.Overlays.Add(overlayPercurso);
        }

        private void AtualizarCaminhoPercurso(double latitude, double longitude)
        {
            if (percursoIniciado == false) return;
            // Garante que isso rode na thread da UI para evitar travamentos
            this.Invoke(new MethodInvoker(delegate
            {
                // -------------------------------------------------------------------
                // CORREÇÃO: Verifica se as variáveis estão nulas e cria na hora!
                // -------------------------------------------------------------------
                if (pontosPercurso == null || rotaPercurso == null || overlayPercurso == null)
                {
                    pontosPercurso = new List<PointLatLng>();
                    overlayPercurso = new GMapOverlay("camada_rota");

                    rotaPercurso = new GMapRoute(pontosPercurso, "Caminho do Veículo");
                    rotaPercurso.Stroke = new Pen(Color.Red, 3); // Linha vermelha de espessura 3

                    overlayPercurso.Routes.Add(rotaPercurso);
                    mapa_percurso.Overlays.Add(overlayPercurso);
                }

                // 1. Cria a coordenada com os dados que chegaram
                PointLatLng novoPonto = new PointLatLng(latitude, longitude);

                // 2. Adiciona a nova coordenada na lista histórica
                pontosPercurso.Add(novoPonto);

                // 3. Adiciona o ponto diretamente na rota do GMap
                rotaPercurso.Points.Add(novoPonto);

                // 4. Força o mapa a redesenhar a linha na tela
                mapa_percurso.UpdateRouteLocalPosition(rotaPercurso);
                mapa_percurso.Invalidate();
            }));
        }

        private void TimerAnimacaoPaineis_Tick(object sender, EventArgs e)
        {
            // -------------------------------------------------------------
            // ANIMAÇÃO DO RPM (Horizontal / Largura)
            // -------------------------------------------------------------
            if (pnlNivelRPM.Width != alvoLarguraRPM)
            {
                // Calcula a diferença entre onde a barra está e onde ela deve ir
                int diferencaRPM = alvoLarguraRPM - pnlNivelRPM.Width;

                // Move 20% da distância por frame (efeito de aceleração/desaceleração realista)
                int passoRPM = diferencaRPM / 5;

                // Se a diferença for muito pequena (ex: 1 ou 2 pixels), o passo daria 0. 
                // Forçamos a andar de 1 em 1 para cravar exatamente no alvo final.
                if (passoRPM == 0) passoRPM = Math.Sign(diferencaRPM);

                // Aplica o movimento
                pnlNivelRPM.Width += passoRPM;
            }

            // -------------------------------------------------------------
            // ANIMAÇÃO DA VELOCIDADE (Vertical / Altura)
            // -------------------------------------------------------------
            if (pnlNivelVelocidade.Height != alvoAlturaVelocidade)
            {
                int diferencaVel = alvoAlturaVelocidade - pnlNivelVelocidade.Height;
                int passoVel = diferencaVel / 5;

                if (passoVel == 0) passoVel = Math.Sign(diferencaVel);

                pnlNivelVelocidade.Height += passoVel;
            }

            // -------------------------------------------------------------
            // ANIMAÇÃO DOS MAPAS (Deslizamento suave)
            // -------------------------------------------------------------
            if (mapasConfigurados)
            {
                if (Math.Abs(alvoLat - atualLat) > 0.0000001 || Math.Abs(alvoLon - atualLon) > 0.0000001)
                {
                    // Avança 10% da distância por frame
                    atualLat += (alvoLat - atualLat) * 0.1;
                    atualLon += (alvoLon - atualLon) * 0.1;

                    GMap.NET.PointLatLng posicaoSuave = new GMap.NET.PointLatLng(atualLat, atualLon);

                    // 1. Move o centro da câmera dos mapas
                    mapa_painel.Position = posicaoSuave;
                    mapa_percurso.Position = posicaoSuave;

                    // 2. MOVE OS SEUS ÍCONES PERSONALIZADOS JUNTO COM A CÂMERA!
                    iconeCarroPainel.Position = posicaoSuave;
                    iconeCarroPercurso.Position = posicaoSuave;
                }
            }


        }

        #region Botão Sair
        private void btnSair_Click(object sender, EventArgs e)
        {
            Close();
        }
        #endregion

        private void Form1_Load(object sender, EventArgs e)
        {
            #region Config_Port

            String[] valoresPort = SerialPort.GetPortNames();

            for (int i = 0; i < valoresPort.Length; i++)
            {
                cbbCom.Items.Add(valoresPort[i]);
            }

            cbbCom.Text = "COM1";

            #endregion

            #region Config_Baund

            int[] valores_baund = { 9600, 115200 };

            for (int i = 0; i < valores_baund.Length; i++)
            {
                cbbBaund.Items.Add(valores_baund[i].ToString());
            }
            cbbBaund.Text = "9600";

            #endregion



        }

        #region Botão Conectar
        private void btnConectar_Click(object sender, EventArgs e)
        {
            if (serialPort1.IsOpen == true)
            {
                serialPort1.Close();
            }

            else
            {
                serialPort1.PortName = cbbCom.Text;
                serialPort1.BaudRate = int.Parse(cbbBaund.Text);

            }

            try
            {
                serialPort1.Open();

                btnConectar.Enabled = false;
                btnDesconectar.Enabled = true;
                btnSair.Enabled = false;

                cbbBaund.Enabled = false;
                cbbCom.Enabled = false;
            }

            catch
            {
                MessageBox.Show("ERRO 1: FALHA DE COMUNICAÇÃO COM A PORTA!");

                btnConectar.Enabled = true;
                btnDesconectar.Enabled = true;
                btnSair.Enabled = true;

                cbbBaund.Enabled = true;
                cbbCom.Enabled = true;
            }

        }
        #endregion

        #region Botão Desconectar
        private void btnDesconectar_Click(object sender, EventArgs e)
        {
            try
            {
                serialPort1.Close();

                btnConectar.Enabled = true;
                btnDesconectar.Enabled = true;
                btnSair.Enabled = true;

                cbbBaund.Enabled = true;
                cbbCom.Enabled = true;

            }

            catch
            {
                MessageBox.Show("ERRO 1: FALHA DE COMUNICAÇÃO COM A PORTA!");

                btnConectar.Enabled = false;
                btnDesconectar.Enabled = true;
                btnSair.Enabled = false;

                cbbBaund.Enabled = false;
                cbbCom.Enabled = false;
            }
        }
        #endregion

        #region Botão Enviar Dados
        private void btnEnviar_Click(object sender, EventArgs e)
        {
            if (serialPort1.IsOpen == true)
            {
                serialPort1.Write(txtEnviar.Text);

                txtEnviar.Text = null;
            }
            else
            {
                MessageBox.Show("Erro 2: A PORTA NÃO ESTÁ ABERTA!");
            }
        }

        private void btnApagar_Click(object sender, EventArgs e)
        {
            txtRecepcao.Text = null;
            txtRecepcao_Linha.Text = null;
        }

        private void btnON_Click(object sender, EventArgs e)
        {
            serialPort1.Write("a");
        }

        private void btOFF_Click(object sender, EventArgs e)
        {
            serialPort1.Write("b");
        }

        #endregion

        #region ESTATÍSTICAS DE DESEMPENHO - VELOCIDADE E TEMPERATURA
        private void btnGerarGrafico_Click(object sender, EventArgs e)
        {
            // Verifica se o ficheiro de dados (CSV) já existe
            if (!System.IO.File.Exists(caminhoArquivo))
            {
                MessageBox.Show("O ficheiro de dados ainda não foi gerado.");
                return;
            }

            try
            {
                string[] linhas = System.IO.File.ReadAllLines(caminhoArquivo);

                // Limpa apenas os PONTOS antigos para não perder a configuração do Design
                velocidade_comp.Series[0].Points.Clear();
                temperatura_comp.Series[0].Points.Clear();

                // 1. VARIÁVEIS PARA OS CÁLCULOS DE VELOCIDADE
                double somaVelocidades = 0;
                double velocidadeMaxima = -1;
                int quantidadePicos = 0;
                string horarioPico = "-";
                string ultimoHorarioPico = "-";

                // Variáveis de controlo para o Detetor de Picos de Velocidade
                double velAnterior = -1;
                bool velSubindo = false;
                string horarioAnteriorVel = "";

                // 1.1 VARIÁVEIS PARA OS CÁLCULOS DE TEMPERATURA
                double somaTemperaturas = 0;
                double temperaturaMaxima = -999;
                int quantidadePicosTemp = 0;
                string horarioPicoTemp = "-";
                string ultimoHorarioPicoTemp = "-";

                // === NOVAS VARIÁVEIS: FAIXAS DE TEMPERATURA ===
                int qntNormal = 0;
                int qntAtencao = 0;
                int qntCritico = 0;
                // ==============================================

                // Variáveis de controlo para o Detetor de Picos de Temperatura
                double tempAnterior = -999;
                bool tempSubindo = false;
                string horarioAnteriorTemp = "";

                int contagemAmostras = 0;

                // 2. CICLO PARA LER OS DADOS
                for (int i = 1; i < linhas.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(linhas[i])) continue;

                    string[] colunas = linhas[i].Split(',');

                    // Agora o CSV tem 8 colunas. Vamos garantir que tem pelo menos a Data, Vel e Temp.
                    if (colunas.Length >= 3)
                    {
                        string horario = colunas[0];

                        // ==================================================================
                        // LÊ AS COLUNAS CORRETAS COM BASE NO NOVO PROTOCOLO CSV
                        // colunas[1] = Velocidade
                        // colunas[2] = Temperatura
                        // ==================================================================
                        bool leuVelocidade = double.TryParse(colunas[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double velocidade);
                        bool leuTemperatura = double.TryParse(colunas[2], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double temperatura);

                        if (leuVelocidade && leuTemperatura)
                        {
                            velocidade_comp.Series[0].Points.AddXY(horario, velocidade);
                            temperatura_comp.Series[0].Points.AddXY(horario, temperatura);

                            contagemAmostras++;

                            // ==========================================
                            // --- LÓGICA DE ESTATÍSTICA: VELOCIDADE ---
                            // ==========================================
                            somaVelocidades += velocidade;
                            if (velocidade > velocidadeMaxima) velocidadeMaxima = velocidade;

                            if (velocidade > velAnterior)
                            {
                                velSubindo = true;
                            }
                            else if (velocidade < velAnterior && velSubindo)
                            {
                                quantidadePicos++;
                                ultimoHorarioPico = horarioAnteriorVel;
                                if (quantidadePicos == 1) horarioPico = horarioAnteriorVel;

                                velSubindo = false;
                            }
                            velAnterior = velocidade;
                            horarioAnteriorVel = horario;

                            // ==========================================
                            // --- LÓGICA DE ESTATÍSTICA: TEMPERATURA ---
                            // ==========================================
                            somaTemperaturas += temperatura;
                            if (temperatura > temperaturaMaxima) temperaturaMaxima = temperatura;

                            if (temperatura > tempAnterior)
                            {
                                tempSubindo = true;
                            }
                            else if (temperatura < tempAnterior && tempSubindo)
                            {
                                quantidadePicosTemp++;
                                ultimoHorarioPicoTemp = horarioAnteriorTemp;
                                if (quantidadePicosTemp == 1) horarioPicoTemp = horarioAnteriorTemp;

                                tempSubindo = false;
                            }
                            tempAnterior = temperatura;
                            horarioAnteriorTemp = horario;

                            // === NOVA LÓGICA: ESTADOS DE TEMPERATURA ===
                            if (temperatura < 100)
                            {
                                lblFaixa_critica.Text = "FAIXA NORMAL";
                                lblFaixa_critica.ForeColor = SystemColors.MenuHighlight;

                                qntNormal++;
                            }
                            else if (temperatura >= 100 && temperatura <= 150)
                            {
                                lblFaixa_critica.Text = "ATENÇÃO";
                                lblFaixa_critica.ForeColor = Color.Yellow;

                                qntAtencao++;
                            }
                            else // Acima de 150
                            {
                                lblFaixa_critica.Text = "CRÍTICO";
                                lblFaixa_critica.ForeColor = Color.Red;

                                qntCritico++;
                            }
                            // ==============================================

                            // ==========================================
                            // --- CONTROLO DA ESCALA DO GRÁFICO ---
                            // ==========================================
                            int limitePontos = 80;
                            if (velocidade_comp.Series[0].Points.Count > limitePontos)
                                velocidade_comp.Series[0].Points.RemoveAt(0);

                            if (temperatura_comp.Series[0].Points.Count > limitePontos)
                                temperatura_comp.Series[0].Points.RemoveAt(0);
                        }
                    }
                }

                // 3. APRESENTAÇÃO DOS RESULTADOS NAS LABELS DO PAINEL
                if (contagemAmostras > 0)
                {
                    double velocidadeMedia = Math.Round(somaVelocidades / contagemAmostras, 2);
                    double temperaturaMedia = Math.Round(somaTemperaturas / contagemAmostras, 2);

                    amostras_lidas.Text = contagemAmostras.ToString();
                    velocidade_media.Text = velocidadeMedia.ToString("0.00");
                    velocidade_maxima.Text = velocidadeMaxima.ToString();
                    periodo_visto.Text = horarioPico;
                    ultimo_pico.Text = ultimoHorarioPico;
                    picos.Text = quantidadePicos.ToString();

                    temp_media.Text = temperaturaMedia.ToString("0.00");
                    temp_max.Text = temperaturaMaxima.ToString();
                    temp_pico_primeiro.Text = horarioPicoTemp;
                    temp_pico_ultimo.Text = ultimoHorarioPicoTemp;
                    quantidade_pico_temp.Text = quantidadePicosTemp.ToString();

                    // === CÁLCULO E APRESENTAÇÃO DAS PERCENTAGENS E QUANTIDADES ===
                    double percNormal = ((double)qntNormal / contagemAmostras) * 100;
                    double percAtencao = ((double)qntAtencao / contagemAmostras) * 100;
                    double percCritico = ((double)qntCritico / contagemAmostras) * 100;

                    lblQnt_normal.Text = qntNormal.ToString();
                    lblQnt_atencao.Text = qntAtencao.ToString();
                    lblQnt_critico.Text = qntCritico.ToString();

                    lblPorcentagem_norm.Text = percNormal.ToString("0.0") + "%";
                    lblPorcentagem_atencao.Text = percAtencao.ToString("0.0") + "%";
                    lblPorcentagem_critico.Text = percCritico.ToString("0.0") + "%";
                    // =============================================================
                }
                else
                {
                    MessageBox.Show("Nenhum dado numérico válido de telemetria foi encontrado nas colunas.");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erro ao ler o ficheiro e gerar os dados: " + ex.Message);
            }
        }

        private void gerar_relatorio_Click(object sender, EventArgs e)
        {
            try
            {
                // 1. Verifica se as labels estão vazias (impede o utilizador de gerar relatório sem dados)
                if (string.IsNullOrWhiteSpace(amostras_lidas.Text) || amostras_lidas.Text == "-")
                {
                    MessageBox.Show("Gere os dados no gráfico primeiro antes de exportar o relatório!", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                // 2. Abre a janela do Windows para o utilizador escolher a pasta para salvar o ficheiro
                SaveFileDialog salvarDialogo = new SaveFileDialog();
                salvarDialogo.Filter = "Ficheiro CSV (*.csv)|*.csv";
                salvarDialogo.Title = "Salvar Relatório de Desempenho";

                // Sugere um nome de ficheiro automático com a data e hora atual
                salvarDialogo.FileName = $"Relatorio_Telemetria_{DateTime.Now:yyyyMMdd_HHmm}.csv";

                // Se o utilizador clicou em "Salvar" na janelinha
                if (salvarDialogo.ShowDialog() == DialogResult.OK)
                {
                    // Cria a primeira linha (Cabeçalho das colunas do Excel) - COM TODAS AS ESTATÍSTICAS
                    string cabecalho = "Total de Amostras,Velocidade Media,Velocidade Maxima,Horario 1o Pico Vel,Horario Ultimo Pico Vel,Quantidade Picos Vel,Temperatura Media,Temperatura Maxima,Horario 1o Pico Temp,Horario Ultimo Pico Temp,Quantidade Picos Temp,Qtd Temp Normal,Perc Temp Normal,Qtd Temp Atencao,Perc Temp Atencao,Qtd Temp Critica,Perc Temp Critica\n";

                    // Pega nos dados diretamente das Labels do teu ecrã, respeitando a ordem do cabeçalho
                    string dados = $"\"{amostras_lidas.Text}\"," +
                                   $"\"{velocidade_media.Text}\"," +
                                   $"\"{velocidade_maxima.Text}\"," +
                                   $"\"{periodo_visto.Text}\"," +
                                   $"\"{ultimo_pico.Text}\"," +
                                   $"\"{picos.Text}\"," +
                                   $"\"{temp_media.Text}\"," +
                                   $"\"{temp_max.Text}\"," +
                                   $"\"{temp_pico_primeiro.Text}\"," +
                                   $"\"{temp_pico_ultimo.Text}\"," +
                                   $"\"{quantidade_pico_temp.Text}\"," +
                                   // --- NOVAS ESTATÍSTICAS AQUI ---
                                   $"\"{lblQnt_normal.Text}\"," +
                                   $"\"{lblPorcentagem_norm.Text}\"," +
                                   $"\"{lblQnt_atencao.Text}\"," +
                                   $"\"{lblPorcentagem_atencao.Text}\"," +
                                   $"\"{lblQnt_critico.Text}\"," +
                                   $"\"{lblPorcentagem_critico.Text}\"\n";

                    // Escreve o cabeçalho e os dados no ficheiro escolhido
                    System.IO.File.WriteAllText(salvarDialogo.FileName, cabecalho + dados);

                    MessageBox.Show("Relatório exportado com sucesso para:\n" + salvarDialogo.FileName, "Sucesso", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erro ao gerar o ficheiro de relatório: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void limpar_dados_Click(object sender, EventArgs e)
        {
            try
            {
                // 1. Apaga o ficheiro principal de telemetria
                if (System.IO.File.Exists(caminhoArquivo))
                {
                    System.IO.File.Delete(caminhoArquivo);
                }

                // 2. Limpa o gráfico do ecrã
                if (velocidade_comp.Series.Count > 0)
                {
                    velocidade_comp.Series[0].Points.Clear();
                }

                if (temperatura_comp.Series.Count > 0)
                {
                    temperatura_comp.Series[0].Points.Clear();
                }

                // 3. Reseta os textos das Labels VELOCIDADE
                amostras_lidas.Text = "-";
                velocidade_media.Text = "-";
                velocidade_maxima.Text = "-";
                periodo_visto.Text = "-";
                ultimo_pico.Text = "-";
                picos.Text = "-";

                // 4. Reseta os textos das Labels TEMPERATURA
                temp_media.Text = "-";
                temp_max.Text = "-";
                temp_pico_primeiro.Text = "-";
                temp_pico_ultimo.Text = "-";
                quantidade_pico_temp.Text = "-";

                // 5. Reseta os textos das Labels de ESTADOS DE TEMPERATURA
                lblQnt_normal.Text = "-";
                lblPorcentagem_norm.Text = "-";
                lblQnt_atencao.Text = "-";
                lblPorcentagem_atencao.Text = "-";
                lblQnt_critico.Text = "-";
                lblPorcentagem_critico.Text = "-";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erro ao tentar limpar os dados: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        #endregion

        private void btnLimpar_Click(object sender, EventArgs e)
        {
            // Verifica se a rota já foi inicializada para evitar o erro de NullReference
            if (pontosPercurso != null && rotaPercurso != null)
            {
                // 1. Limpa o histórico de coordenadas armazenadas
                pontosPercurso.Clear();

                // 2. Limpa os pontos que formam a linha desenhada no GMap
                rotaPercurso.Points.Clear();

                // 3. Força o mapa a atualizar-se para apagar a linha do ecrã
                mapa_percurso.UpdateRouteLocalPosition(rotaPercurso);
                mapa_percurso.Invalidate();

                // MessageBox.Show("Percurso limpo com sucesso!", "Limpeza", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show("Ainda não existe nenhum percurso para limpar.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void btnSalvar_Click(object sender, EventArgs e)
        {
            try
            {
                // Cria a caixa de diálogo para o utilizador escolher onde guardar o ficheiro
                using (SaveFileDialog dialogGuardar = new SaveFileDialog())
                {
                    dialogGuardar.Title = "Guardar Imagem do Percurso";
                    dialogGuardar.Filter = "Imagem PNG (*.png)|*.png|Imagem JPEG (*.jpg)|*.jpg";

                    // Sugere um nome automático com a data e hora atuais
                    dialogGuardar.FileName = "Percurso_Telemetria_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");

                    // Se o utilizador clicar em "Guardar" / "OK" na janela
                    if (dialogGuardar.ShowDialog() == DialogResult.OK)
                    {
                        // Tira a "fotografia" ao GMap atual
                        Image imagemDoMapa = mapa_percurso.ToImage();

                        if (imagemDoMapa != null)
                        {
                            // Guarda a imagem no formato selecionado pelo utilizador
                            if (dialogGuardar.FileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                            {
                                imagemDoMapa.Save(dialogGuardar.FileName, System.Drawing.Imaging.ImageFormat.Jpeg);
                            }
                            else
                            {
                                imagemDoMapa.Save(dialogGuardar.FileName, System.Drawing.Imaging.ImageFormat.Png);
                            }

                            MessageBox.Show("Imagem do percurso guardada com sucesso!", "Sucesso", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            MessageBox.Show("Não foi possível gerar a imagem. O mapa pode ainda não estar carregado.", "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ocorreu um erro ao tentar guardar a imagem:\n" + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private double CalcularDistanciaMetros(double lat1, double lon1, double lat2, double lon2)
        {
            double raioTerra = 6371000; // Raio da Terra em metros
            double lat1Rad = lat1 * Math.PI / 180.0;
            double lat2Rad = lat2 * Math.PI / 180.0;
            double deltaLat = (lat2 - lat1) * Math.PI / 180.0;
            double deltaLon = (lon2 - lon1) * Math.PI / 180.0;

            double a = Math.Sin(deltaLat / 2) * Math.Sin(deltaLat / 2) +
                       Math.Cos(lat1Rad) * Math.Cos(lat2Rad) *
                       Math.Sin(deltaLon / 2) * Math.Sin(deltaLon / 2);

            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));

            return raioTerra * c; // Retorna a distância em metros
        }
        private void btnSet_Click(object sender, EventArgs e)
        {
            // 1. Zera a variável que guarda o número de voltas
            contadorVoltas = 0;

            // 2. Atualiza imediatamente o painel visual
            lblVoltas.Text = "0";

            // 3. Força o sistema a capturar a próxima coordenada GPS como o novo Ponto Zero
            pontoLargadaDefinido = false;

            // 4. Reseta a flag de segurança de distância
            carroAfastouDaLargada = false;
        }

        private void btnIniciar_Click(object sender, EventArgs e)
        {
            // Se o percurso NÃO estava iniciado, vamos iniciá-lo
            if (percursoIniciado == false)
            {
                percursoIniciado = true;
                btnIniciar.Text = "Parar Percurso"; // Muda o texto do botão
                btnIniciar.BackColor = Color.Red;   // Muda a cor para indicar que está gravando

                // Garante que a linha de largada seja definida no exato momento que clicou em Iniciar
                pontoLargadaDefinido = false;
                carroAfastouDaLargada = false;

                // MessageBox.Show("Gravação do percurso e contagem de voltas iniciada!", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                // Se já estava iniciado, o botão serve para PARAR
                percursoIniciado = false;
                btnIniciar.Text = "Iniciar Percurso"; // Volta o texto ao normal
                btnIniciar.BackColor = Color.Green; // Volta a cor padrão

                MessageBox.Show("Gravação do percurso pausada.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}