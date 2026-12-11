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
                bat 'start /B kubectl port-forward service/sqlserver 1435:1433 > nul 2>&1'
                
                bat 'start /B cmd /c "set SERVER_PORT=8890 && dotnet run --project server/Server.csproj --configuration Release > server.log 2>&1"'
                
                bat 'powershell -Command "Start-Sleep -Seconds 8"'
                
                bat 'echo --- SERVER LOG ---'
                bat 'type server.log || echo No server log'
                bat 'echo ------------------'
                
                withEnv([
                    'ConnectionStrings__Primary=Server=127.0.0.1,1435;Database=RIOT;User Id=sa;Password=Signa_L1S_PaSS;TrustServerCertificate=True;',
                    'ConnectionStrings__Replica=Server=127.0.0.1,1435;Database=RIOT_REPLICA;User Id=sa;Password=Signa_L1S_PaSS;TrustServerCertificate=True;',
                    'SERVER_PORT=8890'
                ]) {
                    bat 'dotnet test tests/tests.csproj --configuration Release --no-build --logger "trx"'
                }
                
                bat 'taskkill /F /IM dotnet.exe > nul 2>&1 || exit 0'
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
                bat "docker save ${IMAGE_NAME}:${env.BUILD_NUMBER} | docker exec -i desktop-control-plane ctr -n k8s.io images import -"
                bat "kubectl set image deployment/${K8S_DEPLOYMENT} ${K8S_CONTAINER}=${IMAGE_NAME}:${env.BUILD_NUMBER}"
                bat "kubectl rollout status deployment/${K8S_DEPLOYMENT} --timeout=120s"
                bat "kubectl get pods -l app=${K8S_DEPLOYMENT}"
            }
        }
    }

    post {
        success { echo "Deployed ${IMAGE_NAME}:${env.BUILD_NUMBER}" }
        failure { echo "Pipeline FAILED" }
    }
}