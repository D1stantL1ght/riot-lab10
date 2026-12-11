pipeline {
    agent any

    environment {
        IMAGE_NAME     = "lab10-server"
        K8S_DEPLOYMENT = "riot-server-cicd"
        K8S_CONTAINER  = "server"
    }

    stages {
        stage('Checkout') {
            steps {
                checkout scm
                bat 'git log -1 --oneline'
            }
        }
        stage('Restore') {
            steps { 
                bat 'dotnet restore tests/tests.csproj' 
            }
        }
        stage('Build') {
            steps { 
                bat 'dotnet build tests/tests.csproj --configuration Release --no-restore' 
            }
        }
        stage('Test') {
            steps {
                // 1. Запускаем port-forward в фоне (Jenkins сам пробросит порт из кластера)
                bat '''
                    start /B kubectl port-forward service/sqlserver 1435:1433 > nul 2>&1
                    timeout /t 5 /nobreak > nul
                '''
                
                // 2. Запускаем тесты с жестко заданной строкой подключения через порт 1435
                withEnv([
                    'ConnectionStrings__Primary=Server=127.0.0.1,1435;Database=RIOT;User Id=sa;Password=Signa_L1S_PaSS;TrustServerCertificate=True;',
                    'ConnectionStrings__Replica=Server=127.0.0.1,1435;Database=RIOT_REPLICA;User Id=sa;Password=Signa_L1S_PaSS;TrustServerCertificate=True;'
                ]) {
                    bat 'dotnet test tests/tests.csproj --configuration Release --no-build --logger "trx"'
                }
                
                // 3. Убиваем фоновый процесс port-forward, чтобы не висел
                bat 'taskkill /F /IM kubectl.exe > nul 2>&1 || exit 0'
            }
        }
        stage('Package') {
            steps {
                bat "docker build -t ${IMAGE_NAME}:${env.BUILD_NUMBER} -f server/Dockerfile ."
                bat "docker images ${IMAGE_NAME}"
            }
        }
        stage('Deploy') {
            steps {
                // Загружаем образ в kind (Docker Desktop)
                bat "docker save ${IMAGE_NAME}:${env.BUILD_NUMBER} | docker exec -i desktop-control-plane ctr -n k8s.io images import -"
                // Обновляем Deployment
                bat "kubectl set image deployment/${K8S_DEPLOYMENT} ${K8S_CONTAINER}=${IMAGE_NAME}:${env.BUILD_NUMBER}"
                // Ждём завершения обновления
                bat "kubectl rollout status deployment/${K8S_DEPLOYMENT} --timeout=120s"
                // Проверяем статус
                bat "kubectl get pods -l app=${K8S_DEPLOYMENT}"
            }
        }
    }

    post {
        success { echo "Deployed ${IMAGE_NAME}:${env.BUILD_NUMBER}" }
        failure { echo "Pipeline FAILED" }
    }
}