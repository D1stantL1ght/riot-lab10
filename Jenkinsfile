pipeline {
    agent any

    environment {
        IMAGE_NAME    = "lab10-server"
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
                bat 'dotnet test tests/tests.csproj --configuration Release --no-build --logger "trx"'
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